using System.Net.NetworkInformation;
using VpnManager.External;

namespace VpnManager.Tests;

public class ExternalVpnRulesTests {
	[Theory]
	[InlineData("WireGuard Tunnel", (NetworkInterfaceType)53, true)]
	[InlineData("Wintun Userspace Tunnel", (NetworkInterfaceType)53, true)]
	[InlineData("TAP-Windows Adapter V9", (NetworkInterfaceType)53, true)]
	[InlineData("Intel(R) Ethernet Connection (2) I219-V", NetworkInterfaceType.Ethernet, false)]
	[InlineData("WireGuard", NetworkInterfaceType.Ppp, false)]
	public void IsVpnAdapter_FiltersByDescriptionAndType(string d, NetworkInterfaceType t, bool expected) =>
		Assert.Equal(expected, ExternalVpnRules.IsVpnAdapter(d, t, hasIpStack: true));

	// NDIS-фильтры дублируют адаптер: описание то же с суффиксом, но IP-стека у них нет.
	[Theory]
	[InlineData("TAP-Windows Adapter V9-WFP Native MAC Layer LightWeight Filter-0000")]
	[InlineData("TAP-Windows Adapter V9-QoS Packet Scheduler-0000")]
	[InlineData("TAP-Windows Adapter V9-WFP 802.3 MAC Layer LightWeight Filter-0000")]
	public void IsVpnAdapter_SkipsFilterInterfaces(string d) =>
		Assert.False(ExternalVpnRules.IsVpnAdapter(d, (NetworkInterfaceType)53, hasIpStack: false));

	[Theory]
	[InlineData("Local Area Connection", "TAP-Windows Adapter V9", true, "UniVPN")]
	[InlineData("Local Area Connection", "TAP-Windows Adapter V9", false, "Local Area Connection")]
	[InlineData("office", "WireGuard Tunnel", true, "office")]
	public void DisplayName_NamesUniVpnTap(string name, string d, bool running, string expected) =>
		Assert.Equal(expected, ExternalVpnRules.DisplayName(name, d, running));
}

public class AdapterIndexTests {
	[Fact]
	public void TryReadIndex_NoIPv4_ReturnsNull() =>
		Assert.Null(AdapterVpnSource.TryReadIndex(() => throw new NetworkInformationException()));

	[Fact]
	public void TryReadIndex_ReturnsValue() => Assert.Equal(7, AdapterVpnSource.TryReadIndex(() => 7));
}
