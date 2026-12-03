namespace VpnManager.External;

/// <summary>Активное подключение стороннего VPN-клиента. Since = null, если время старта неизвестно.</summary>
public record ExternalVpn(string Id, string Name, DateTimeOffset? Since, long BytesSent, long BytesReceived);

public interface IExternalVpnSource {
	/// <summary>Только активные подключения.</summary>
	IReadOnlyList<ExternalVpn> GetActive();
}
