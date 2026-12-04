using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace VpnManager.External;

/// <summary>Сторонние VPN по сетевым адаптерам Windows. Права администратора не нужны.</summary>
public class AdapterVpnSource : IExternalVpnSource {
	public IReadOnlyList<ExternalVpn> GetActive() {
		var adapters = NetworkInterface.GetAllNetworkInterfaces()
			.Where(a => a.OperationalStatus == OperationalStatus.Up
				&& ExternalVpnRules.IsVpnAdapter(a.Description, a.NetworkInterfaceType,
					a.Supports(NetworkInterfaceComponent.IPv4) || a.Supports(NetworkInterfaceComponent.IPv6)))
			.ToList();
		var result = new List<ExternalVpn>();
		if (adapters.Count == 0) return result;

		var uniVpn = IsRunning("UniVPNCS");
		var created = AddressCreationTimes();
		foreach (var adapter in adapters) {
			try {
				var stats = adapter.GetIPv4Statistics();
				var index = TryReadIndex(() => adapter.GetIPProperties().GetIPv4Properties().Index);
				result.Add(new ExternalVpn(adapter.Id,
					ExternalVpnRules.DisplayName(adapter.Name, adapter.Description, uniVpn),
					index is { } i && created.TryGetValue(i, out var since) ? since : null,
					stats.BytesSent, stats.BytesReceived));
			} catch (NetworkInformationException) {
				// адаптер исчез между перечислением и чтением
			}
		}

		return result;
	}

	/// <summary>У туннеля только с IPv6 нет IPv4-индекса: он всё равно показывается, но без времени старта.</summary>
	public static int? TryReadIndex(Func<int> read) {
		try {
			return read();
		} catch (NetworkInformationException) {
			return null;
		}
	}

	private static bool IsRunning(string processName) {
		var processes = Process.GetProcessesByName(processName);
		foreach (var p in processes) p.Dispose();
		return processes.Length > 0;
	}

	// MIB_UNICASTIPADDRESS_TABLE: строки с отступом 8 байт, по 80 байт.
	private const ushort AfInet = 2;
	private const int FirstRow = 8, RowSize = 80, IndexOffset = 40, CreatedOffset = 72;

	[DllImport("iphlpapi.dll")]
	private static extern int GetUnicastIpAddressTable(ushort family, out IntPtr table);

	[DllImport("iphlpapi.dll")]
	private static extern void FreeMibTable(IntPtr table);

	/// <summary>Индекс интерфейса → когда на нём появился IPv4-адрес.</summary>
	private static Dictionary<int, DateTimeOffset> AddressCreationTimes() {
		var times = new Dictionary<int, DateTimeOffset>();
		if (GetUnicastIpAddressTable(AfInet, out var table) != 0) return times;
		try {
			var count = Marshal.ReadInt32(table);
			for (var i = 0; i < count; i++) {
				var row = table + FirstRow + i * RowSize;
				var fileTime = Marshal.ReadInt64(row, CreatedOffset);
				if (fileTime > 0) times[Marshal.ReadInt32(row, IndexOffset)] = DateTimeOffset.FromFileTime(fileTime);
			}
		} finally {
			FreeMibTable(table);
		}

		return times;
	}
}
