using VpnManager.External;
using VpnManager.Ras;
using VpnManager.ViewModels;
using static VpnManager.Tests.FakeRasService;

namespace VpnManager.Tests;

public class ExternalVpnViewModelTests {
	private static readonly DateTimeOffset T = new(2026, 12, 3, 17, 0, 0, TimeSpan.Zero);

	private sealed class ManualTime : TimeProvider {
		public DateTimeOffset Now { get; set; } = T;
		public override DateTimeOffset GetUtcNow() => Now;
	}

	private sealed class FakeExternalSource : IExternalVpnSource {
		public List<ExternalVpn> Entries { get; set; } = new();
		public Exception? Throw { get; set; }
		public IReadOnlyList<ExternalVpn> GetActive() => Throw != null ? throw Throw : Entries;
	}

	private static ExternalVpn Vpn(DateTimeOffset? since, long sent = 0, long received = 0) =>
		new("id1", "UniVPN", since, sent, received);

	private static (MainViewModel vm, FakeExternalSource source, ManualTime time) Create(params ExternalVpn[] entries) {
		var source = new FakeExternalSource { Entries = entries.ToList() };
		var time = new ManualTime();
		var vm = new MainViewModel(new FakeRasService(), time, external: source);
		vm.Refresh();
		return (vm, source, time);
	}

	[Fact]
	public void Refresh_ShowsExternal() {
		var (vm, _, _) = Create(Vpn(T - new TimeSpan(0, 3, 18)));
		var item = Assert.Single(vm.ExternalItems);
		Assert.Equal("00:03:18", item.DurationText);
		Assert.True(vm.HasExternal);
		Assert.False(vm.IsEmpty);
		Assert.Empty(vm.Items);
	}

	[Fact]
	public void Traffic_CountsFromFirstSeen() {
		var (vm, source, time) = Create(Vpn(T, received: 1000));
		Assert.StartsWith("↓ 0 B", vm.ExternalItems[0].TrafficText);

		time.Now = T.AddSeconds(2);
		source.Entries = new() { Vpn(T, received: 3048) };
		vm.Refresh();
		Assert.Contains("↓ 2 KB", vm.ExternalItems[0].TrafficText);
		Assert.Contains("↓ 1 KB/s", vm.ExternalItems[0].SpeedText);
	}

	[Theory]
	[InlineData(1, 9000)]
	[InlineData(0, 10)]
	public void Traffic_NewSessionResets(int sinceShift, long received) {
		var (vm, source, time) = Create(Vpn(T, received: 5000));
		time.Now = T.AddSeconds(2);
		source.Entries = new() { Vpn(T.AddSeconds(sinceShift), received: received) };
		vm.Refresh();
		Assert.StartsWith("↓ 0 B", vm.ExternalItems[0].TrafficText);
		Assert.Contains("↓ 0 B/s", vm.ExternalItems[0].SpeedText);
	}

	[Fact]
	public void NoSince_DurationFromFirstSeen() {
		var (vm, _, time) = Create(Vpn(null));
		time.Now = T.AddSeconds(5);
		vm.Refresh();
		Assert.Equal("00:00:05", vm.ExternalItems[0].DurationText);
	}

	[Fact]
	public void Gone_IsRemoved() {
		var (vm, source, _) = Create(Vpn(T));
		source.Entries = new();
		vm.Refresh();
		Assert.False(vm.HasExternal);
		Assert.True(vm.IsEmpty);
	}

	[Fact]
	public void External_DoesNotAffectTray() {
		var (vm, _, _) = Create(Vpn(T));
		Assert.False(vm.AnyConnected);
		Assert.Equal("VPN Manager", vm.TooltipText);
	}

	[Fact]
	public void SourceThrows_RasStillRefreshes() {
		var source = new FakeExternalSource { Throw = new InvalidOperationException() };
		var vm = new MainViewModel(new FakeRasService { Entries = new List<VpnEntry> { Off("A") } }, external: source);
		vm.Refresh();
		Assert.Single(vm.Items);
		Assert.Empty(vm.ExternalItems);
	}
}
