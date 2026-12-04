using System.Net.NetworkInformation;

namespace VpnManager.External;

public static class ExternalVpnRules {
	private static readonly string[] Markers = { "WireGuard", "Wintun", "TAP-Windows" };

	/// <summary>
	/// Ppp — это RAS-профили Windows, они уже есть в основном списке.
	/// Без IP-стека — NDIS-фильтры: .NET отдаёт их отдельными адаптерами с тем же описанием и счётчиками.
	/// </summary>
	public static bool IsVpnAdapter(string description, NetworkInterfaceType type, bool hasIpStack) {
		return hasIpStack && type != NetworkInterfaceType.Ppp
			&& Markers.Any(m => description.Contains(m, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>Имя TAP-адаптера ничего не говорит, поэтому при работающем UniVPN подписываем клиентом.</summary>
	public static string DisplayName(string adapterName, string description, bool uniVpnRunning) {
		return uniVpnRunning && description.Contains("TAP-Windows", StringComparison.OrdinalIgnoreCase)
			? "UniVPN"
			: adapterName;
	}
}
