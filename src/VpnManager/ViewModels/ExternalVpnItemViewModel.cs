using VpnManager.External;
using VpnManager.Localization;

namespace VpnManager.ViewModels;

/// <summary>Стороннее подключение: только показ, без действий.</summary>
public class ExternalVpnItemViewModel : ViewModelBase {
	private readonly TimeProvider _time;
	private string _name = "";
	private string? _durationText, _speedText, _trafficText;

	private bool _seen;
	private DateTimeOffset? _since;
	private DateTimeOffset _firstSeen;
	private (long Received, long Sent) _baseline;
	private (DateTimeOffset At, long Received, long Sent) _sample;
	private double _downRate, _upRate;

	public ExternalVpnItemViewModel(string id, TimeProvider time) {
		Id = id;
		_time = time;
	}

	public string Id { get; }

	public string Name {
		get => _name;
		private set => Set(ref _name, value);
	}

	public string? DurationText {
		get => _durationText;
		private set => Set(ref _durationText, value);
	}

	public string? SpeedText {
		get => _speedText;
		private set => Set(ref _speedText, value);
	}

	public string? TrafficText {
		get => _trafficText;
		private set => Set(ref _trafficText, value);
	}

	public string StatusText => Loc.T("Connected");

	public void RefreshStrings() {
		Raise(nameof(StatusText));
	}

	public void Apply(ExternalVpn vpn) {
		var now = _time.GetUtcNow();
		// Счётчики адаптера не обнуляются при переподключении: объём считаем от своей точки отсчёта.
		var newSession = !_seen || vpn.Since != _since
			|| vpn.BytesReceived < _sample.Received || vpn.BytesSent < _sample.Sent;
		if (newSession) {
			_seen = true;
			_since = vpn.Since;
			_firstSeen = now;
			_baseline = (vpn.BytesReceived, vpn.BytesSent);
			_sample = (now, vpn.BytesReceived, vpn.BytesSent);
			_downRate = _upRate = 0;
		} else {
			var seconds = (now - _sample.At).TotalSeconds;
			if (seconds >= 0.9) {
				_downRate = (vpn.BytesReceived - _sample.Received) / seconds;
				_upRate = (vpn.BytesSent - _sample.Sent) / seconds;
				_sample = (now, vpn.BytesReceived, vpn.BytesSent);
			}
		}

		Name = vpn.Name;
		DurationText = DurationFormatter.Format(now - (vpn.Since ?? _firstSeen));
		var downRate = ByteFormatter.FormatRate(_downRate);
		var upRate = ByteFormatter.FormatRate(_upRate);
		SpeedText = $"↓ {downRate}  ↑ {upRate}";
		var down = ByteFormatter.Format(vpn.BytesReceived - _baseline.Received);
		var up = ByteFormatter.Format(vpn.BytesSent - _baseline.Sent);
		TrafficText = $"↓ {down} ({downRate})  ↑ {up} ({upRate})";
	}
}
