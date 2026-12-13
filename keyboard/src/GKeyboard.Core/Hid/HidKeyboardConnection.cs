using GKeyboard.Logging;
using GKeyboard.Protocol;

namespace GKeyboard.Hid;

public enum ExchangeOutcome
{
    Ok,
    Standby,
    Failed,
}

public sealed record ExchangeResult(ExchangeOutcome Outcome, byte[]? Response)
{
    public bool Ok => Outcome == ExchangeOutcome.Ok;
    public bool Standby => Outcome == ExchangeOutcome.Standby;
}

/// <summary>
/// One open vendor-channel connection. All exchanges are serialized; packets are padded to the
/// model's report size. Never throws: failures are reported through ExchangeResult.
/// </summary>
public sealed class HidKeyboardConnection : IDisposable
{
    private readonly IHidLinkFactory _factory;
    private readonly ILog _log;
    private readonly object _sync = new();
    private IHidLink? _link;

    public HidKeyboardConnection(KeyboardModel model, string devicePath, IHidLinkFactory factory, ILog? log = null)
    {
        Model = model;
        DevicePath = devicePath;
        _factory = factory;
        _log = log ?? NullLog.Instance;
    }

    public KeyboardModel Model { get; }
    public string DevicePath { get; private set; }
    public bool IsOpen => _link is not null;

    public void Open()
    {
        lock (_sync)
        {
            Close();
            _link = _factory.Open(DevicePath, Model.UsbTimeoutMs);
        }
    }

    public void Close()
    {
        lock (_sync)
        {
            _link?.Dispose();
            _link = null;
        }
    }

    public ExchangeResult Exchange(byte[] packet)
    {
        lock (_sync)
        {
            if (_link is null) return new ExchangeResult(ExchangeOutcome.Failed, null);

            byte[] request = new byte[Model.PacketSize];
            Array.Copy(packet, request, Math.Min(packet.Length, request.Length));

            var response = new byte[Model.PacketSize];
            try
            {
                _link.DiscardPending(1);
                _log.Write($"{Model.DisplayName} OUT: {Hex(request)}");
                _link.Write(request);
                int count = _link.Read(response);
                if (count <= 0) return new ExchangeResult(ExchangeOutcome.Failed, null);
            }
            catch (Exception e)
            {
                _log.Write($"{Model.DisplayName}: exchange failed: {e.Message}");
                return new ExchangeResult(ExchangeOutcome.Failed, null);
            }

            _log.Write($"{Model.DisplayName} IN:  {Hex(response)}");

            // receiver answers for a keyboard in its own standby instead of data
            if (ReplyParser.IsStandby(response)) return new ExchangeResult(ExchangeOutcome.Standby, response);

            return new ExchangeResult(ExchangeOutcome.Ok, response);
        }
    }

    public bool Send(byte[] packet) => Exchange(packet).Ok;

    public bool SendAll(IReadOnlyList<byte[]> packets)
    {
        foreach (var packet in packets)
            if (!Send(packet)) return false;
        return true;
    }

    /// <summary>Validates that this interface really is the keyboard control channel.</summary>
    public bool Probe() => ReplyParser.IsValidProbeResponse(Exchange(QueryProtocol.BuildProbe(Model)).Response);

    public void Dispose() => Close();

    private static string Hex(byte[] data) =>
        BitConverter.ToString(data, 0, Math.Min(21, data.Length));
}
