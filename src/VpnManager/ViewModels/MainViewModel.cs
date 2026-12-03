using System.Collections.ObjectModel;
using System.Windows.Input;
using VpnManager.External;
using VpnManager.Localization;
using VpnManager.Logging;
using VpnManager.Ras;
using VpnManager.Settings;

namespace VpnManager.ViewModels;

public class MainViewModel : ViewModelBase {
	private readonly IRasService _ras;
	private readonly TimeProvider _time;
	private readonly ISettingsStore _store;
	private readonly AppSettings _settings;
	private readonly TimeSpan? _reconnectDelay;
	private readonly IConnectionLog _log;
	private readonly IExternalVpnSource? _external;
	private bool _hasExternal;
	private bool _isEmpty = true;
	private bool _anyConnected;
	private ICommand? _connectAll;
	private ICommand? _disconnectAll;

	public MainViewModel(IRasService ras, TimeProvider? time = null, ISettingsStore? store = null,
		TimeSpan? reconnectDelay = null, IConnectionLog? log = null,
		IExternalVpnSource? external = null) {
		_ras = ras;
		_time = time ?? TimeProvider.System;
		_store = store ?? new MemorySettingsStore();
		_settings = _store.Load();
		_reconnectDelay = reconnectDelay;
		_log = log ?? new NullConnectionLog();
		_external = external;
	}

	public ObservableCollection<VpnItemViewModel> Items { get; } = new();

	/// <summary>Сторонние VPN: только показ, в трее, настройках и командах не участвуют.</summary>
	public ObservableCollection<ExternalVpnItemViewModel> ExternalItems { get; } = new();

	public bool HasExternal {
		get => _hasExternal;
		private set => Set(ref _hasExternal, value);
	}

	public bool IsEmpty {
		get => _isEmpty;
		private set => Set(ref _isEmpty, value);
	}

	public bool AnyConnected {
		get => _anyConnected;
		private set => Set(ref _anyConnected, value);
	}

	public string EmptyText => Loc.T("NoVpn");

	/// <summary>Подсказка иконки трея: активные VPN. Лимит NotifyIcon.Text — 127 символов.</summary>
	public string TooltipText {
		get {
			var names = Items.Where(x => x.State == VpnState.Connected).Select(x => x.Name).ToList();
			if (names.Count == 0) return "VPN Manager";

			var text = $"VPN Manager — {Loc.T("Connected")}: {string.Join(", ", names)}";
			return text.Length <= 127 ? text : text[..126] + "…";
		}
	}

	/// <summary>"en", "ru" или null (по системному).</summary>
	public string? Language => _settings.Language;

	public bool HotkeyEnabled => _settings.HotkeyEnabled;

	/// <summary>"light", "dark" или null (по системной).</summary>
	public string? Theme => _settings.Theme;

	public void SetTheme(string? theme) {
		_settings.Theme = theme;
		_store.Save(_settings);
	}

	public bool NotificationsEnabled => _settings.NotificationsEnabled;

	public void SetNotificationsEnabled(bool enabled) {
		_settings.NotificationsEnabled = enabled;
		_store.Save(_settings);
	}

	/// <summary>События соединений всех профилей (обрыв, ошибка) для уведомлений.</summary>
	public event Action<ConnectionEvent>? Happened;

	public void SetHotkeyEnabled(bool enabled) {
		_settings.HotkeyEnabled = enabled;
		_store.Save(_settings);
	}

	public void SetLanguage(string? language) {
		_settings.Language = language;
		_store.Save(_settings);
		Loc.SetLanguage(language);
		Raise(nameof(EmptyText));
		Raise(nameof(ConnectPinnedTip));
		Raise(nameof(DisconnectAllTip));
		Raise(nameof(SettingsTip));
		foreach (var item in Items) item.RefreshStrings();
		foreach (var item in ExternalItems) item.RefreshStrings();
	}

	/// <summary>Один шаг опроса на вызывающем потоке (для тестов).</summary>
	public void Refresh() {
		ApplyExternal(ReadExternal());
		Apply(_ras.GetEntries());
	}

	/// <summary>
	/// Опрос RAS в фоне, применение результата на вызывающем (UI) потоке.
	/// RAS-вызовы могут блокироваться, пока идёт RasDial/RasHangUp, поэтому UI-поток их не делает.
	/// </summary>
	public async Task RefreshAsync() {
		var (entries, external) = await Task.Run(() => (_ras.GetEntries(), ReadExternal()));
		ApplyExternal(external);
		Apply(entries);
	}

	// Сбой чтения адаптеров не должен останавливать обновление Windows-профилей.
	private IReadOnlyList<ExternalVpn> ReadExternal() {
		try {
			return _external?.GetActive() ?? Array.Empty<ExternalVpn>();
		} catch (Exception) {
			return Array.Empty<ExternalVpn>();
		}
	}

	private void ApplyExternal(IReadOnlyList<ExternalVpn> entries) {
		for (var i = ExternalItems.Count - 1; i >= 0; i--)
			if (!entries.Any(e => e.Id == ExternalItems[i].Id))
				ExternalItems.RemoveAt(i);

		foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)) {
			var item = ExternalItems.FirstOrDefault(x => x.Id == entry.Id);
			if (item == null) {
				item = new ExternalVpnItemViewModel(entry.Id, _time);
				item.Apply(entry);
				var at = ExternalItems.TakeWhile(x =>
					StringComparer.CurrentCultureIgnoreCase.Compare(x.Name, item.Name) <= 0).Count();
				ExternalItems.Insert(at, item);
			} else {
				item.Apply(entry);
			}
		}

		HasExternal = ExternalItems.Count > 0;
	}

	private void UpdateIsEmpty() {
		IsEmpty = !HasExternal && Items.All(x => x.IsHidden);
	}

	private void Apply(IReadOnlyList<VpnEntry> entries) {
		for (var i = Items.Count - 1; i >= 0; i--)
			if (!entries.Any(e => e.Name == Items[i].Name))
				Items.RemoveAt(i);

		foreach (var entry in entries) {
			var item = Items.FirstOrDefault(x => x.Name == entry.Name);
			if (item == null) {
				item = new VpnItemViewModel(entry.Name, _ras, _time, _reconnectDelay) {
					IsPinned = _settings.Pinned.Contains(entry.Name),
					AutoReconnect = _settings.AutoReconnect.Contains(entry.Name),
					ConnectOnStart = _settings.ConnectOnStart.Contains(entry.Name),
					IsHidden = _settings.Hidden.Contains(entry.Name)
				};
				item.PreferencesChanged += OnPreferencesChanged;
				item.Happened += e => {
					_log.Write(e);
					Happened?.Invoke(e);
				};
				Items.Add(item);
			}

			item.Apply(entry);
		}

		Resort();
		UpdateIsEmpty();
		AnyConnected = Items.Any(x => x.State == VpnState.Connected);
	}

	/// <summary>При запуске приложения подключить отключённые профили с флагом «подключать при запуске».</summary>
	public Task ConnectOnStartAsync() {
		var targets = Items.Where(x => x.ConnectOnStart && x.State == VpnState.Disconnected).ToList();
		return Task.WhenAll(targets.Select(x => x.ToggleAsync()));
	}

	/// <summary>
	/// Подключить закреплённые отключённые профили (скрытые не трогаем). Только закреплённые:
	/// Windows ограничивает число одновременных VPN, «все» упирается в лимит.
	/// </summary>
	public Task ConnectPinnedAsync() {
		var targets = Items.Where(x => x.IsPinned && !x.IsHidden && x.State is VpnState.Disconnected or VpnState.Error).ToList();
		return Task.WhenAll(targets.Select(x => x.ToggleAsync()));
	}

	/// <summary>Отключить все подключённые и подключающиеся профили, включая скрытые.</summary>
	public Task DisconnectAllAsync() {
		var targets = Items.Where(x => x.State is VpnState.Connected or VpnState.Connecting).ToList();
		return Task.WhenAll(targets.Select(x => x.ToggleAsync()));
	}

	public ICommand ConnectPinnedCommand => _connectAll ??= new RelayCommand(ConnectPinnedAsync);

	public ICommand DisconnectAllCommand => _disconnectAll ??= new RelayCommand(DisconnectAllAsync);

	public string ConnectPinnedTip => Loc.T("ConnectPinned");

	public string DisconnectAllTip => Loc.T("DisconnectAll");

	public string SettingsTip => Loc.T("VpnSettings");

	/// <summary>Имена скрытых профилей (для меню трея).</summary>
	public IReadOnlyList<string> HiddenNames => Items.Where(x => x.IsHidden).Select(x => x.Name).ToList();

	public void Unhide(string name) {
		var item = Items.FirstOrDefault(x => x.Name == name);
		if (item != null) item.IsHidden = false;
	}

	private void OnPreferencesChanged() {
		_settings.Pinned = Items.Where(x => x.IsPinned).Select(x => x.Name).ToList();
		_settings.AutoReconnect = Items.Where(x => x.AutoReconnect).Select(x => x.Name).ToList();
		_settings.ConnectOnStart = Items.Where(x => x.ConnectOnStart).Select(x => x.Name).ToList();
		_settings.Hidden = Items.Where(x => x.IsHidden).Select(x => x.Name).ToList();
		_store.Save(_settings);
		Resort();
		UpdateIsEmpty();
	}

	// Закреплённые сверху, внутри групп по имени. Элементы не пересоздаются, только двигаются.
	private void Resort() {
		var sorted = Items
			.OrderByDescending(x => x.IsPinned)
			.ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
			.ToList();
		for (var i = 0; i < sorted.Count; i++) {
			var cur = Items.IndexOf(sorted[i]);
			if (cur != i) Items.Move(cur, i);
		}
	}
}
