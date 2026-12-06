using Assets.Scripts.Server;
using Assets.Scripts.Server.Gameplay;
using Assets.Scripts.Server.Gameplay.Mouse;
using Newtonsoft.Json.Linq;
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TMPro.EditorUtilities;
using UnityEngine;

public class PingClient : MonoBehaviour
{
    [SerializeField] private string host = "127.0.0.1";
    [SerializeField] private int port = 80;

    private TcpClient _client;
    private NetworkStream _stream;
    private CancellationTokenSource _cancelTokenSrc;

    private int _clientId = -1;

    private readonly ConcurrentQueue<(RpcMessageType Type, byte[] Payload)> _incomingQueue = new();

    private static readonly ConcurrentQueue<ServerTickResponse> _tickQueue = new();
    public static ConcurrentQueue<ServerTickResponse> Queue => _tickQueue;

    async void Start()
    {
        _cancelTokenSrc = new CancellationTokenSource();
        try
        {
            await ConnectAsync(_cancelTokenSrc.Token);
            _ = Task.Run(() => ReceiveLoopAsync(_cancelTokenSrc.Token), _cancelTokenSrc.Token);
            await SendPingAsync(_cancelTokenSrc.Token);
            await SendStartSimAsync("{\"mapId\":201,\"rulesetId\":101}", _cancelTokenSrc.Token);
        }
        catch (Exception ex)
        {
            Debug.LogError($"TCP error: {ex.Message}");
        }
    }

    private void Update()
    {
        while (_incomingQueue.TryDequeue(out var msg))
        {
            switch (msg.Type)
            {
                case RpcMessageType.Ping:
                    Debug.Log("Received RPC response: Ping (1)");
                    break;
                case RpcMessageType.StartSimulation:
                    if (msg.Payload == null || msg.Payload.Length == 0)
                    {
                        Debug.LogWarning("Received StartSimulation response with empty payload.");
                        break;
                    }

                    string jsonStartSimResponse = Encoding.UTF8.GetString(msg.Payload);
                    Debug.Log($"Received StartSimulation JSON: {jsonStartSimResponse}");
                    break;
                case RpcMessageType.IdSync:
                    int netClientId = BitConverter.ToInt32(msg.Payload, 0);
                    _clientId = IPAddress.NetworkToHostOrder(netClientId);
                    Debug.Log($"Received RPC message: {msg.Type}; _clientId={_clientId}");
                    break;
                case RpcMessageType.SimulationResponse:
                    if (msg.Payload == null || msg.Payload.Length == 0)
                    {
                        Debug.LogWarning("Received SimulationResponse response with empty payload.");
                        break;
                    }

                    string jsonSimResponse = Encoding.UTF8.GetString(msg.Payload);
                    Debug.Log($"Received SimulationResponse JSON: {jsonSimResponse}");
                    JToken token = JToken.Parse(jsonSimResponse);
                    ServerTickResponse tickResponse = token.ToObject<ServerTickResponse>();
                    _tickQueue.Enqueue(tickResponse);
                    break;
                default:
                    Debug.Log($"Received RPC message: {msg.Type} ({(ushort)msg.Type})");
                    break;
            }
        }
    }

    private void OnDestroy() => Cleanup();
    private void OnApplicationQuit() => Cleanup();

    public async Task ConnectAsync(CancellationToken ct)
    {
        _client = new TcpClient
        {
            NoDelay = true // Disable Nagle's algorithm for lower latency in games/realtime apps
        };

        using var registration = ct.Register(() =>
        {
            try { _client?.Close(); }
            catch { }
        });

        Task connectTask = _client.ConnectAsync(host, port);
        Task timeoutTask = Task.Delay(5000, ct);

        Task completed = await Task.WhenAny(connectTask, timeoutTask);

        if (completed == timeoutTask)
        {
            ct.ThrowIfCancellationRequested();
            try { _client?.Close(); } catch { }
            throw new TimeoutException($"Connection to {host}:{port} timed out after 5000 ms.");
        }

        await connectTask; // Propagates any real socket exception cleanly
        ct.ThrowIfCancellationRequested();

        _stream = _client.GetStream();
        Debug.Log($"Connected to {host}:{port}");
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        byte[] headerBuf = new byte[sizeof(ushort)];

        while (!ct.IsCancellationRequested && _stream != null && _client?.Connected == true)
        {
            RpcMessageType msgType = await ReadMessageType(headerBuf, ct).ConfigureAwait(false);

            byte[] payload = await ReadBodyForMessageAsync(msgType, ct).ConfigureAwait(false);

            _incomingQueue.Enqueue((msgType, payload));
        }
    }

    public async Task SendPingAsync(CancellationToken ct)
    {
        if (_stream == null || _client == null || !_client.Connected)
            throw new InvalidOperationException("Not connected to server.");

        // Equivalent to htons((uint16_t)RpcMessageType::ping)
        short netPingType = IPAddress.HostToNetworkOrder((short)RpcMessageType.Ping);
        byte[] pingHeader = BitConverter.GetBytes(netPingType);

        await _stream.WriteAsync(pingHeader, 0, pingHeader.Length, ct);
        await _stream.FlushAsync(ct);
    }

    public async Task SendStartSimAsync(string jsonPayload = null, CancellationToken ct = default)
    {
        if (_stream == null || _client == null || !_client.Connected)
            throw new InvalidOperationException("Not connected to server.");

        byte[] jsonBytes = string.IsNullOrEmpty(jsonPayload)
            ? Array.Empty<byte>()
            : Encoding.UTF8.GetBytes(jsonPayload);

        short netMsgType = IPAddress.HostToNetworkOrder((short)RpcMessageType.StartSimulation);
        byte[] headerBytes = BitConverter.GetBytes(netMsgType);

        int netJsonSize = IPAddress.HostToNetworkOrder(jsonBytes.Length);
        byte[] sizeBytes = BitConverter.GetBytes(netJsonSize);

        byte[] frame = new byte[headerBytes.Length + sizeBytes.Length + jsonBytes.Length];
        Buffer.BlockCopy(headerBytes, 0, frame, 0, headerBytes.Length);
        Buffer.BlockCopy(sizeBytes, 0, frame, headerBytes.Length, sizeBytes.Length);
        if (jsonBytes.Length > 0)
        {
            Buffer.BlockCopy(jsonBytes, 0, frame, headerBytes.Length + sizeBytes.Length, jsonBytes.Length);
        }

        await _stream.WriteAsync(frame, 0, frame.Length, ct).ConfigureAwait(false);
        await _stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private async Task<RpcMessageType> ReadMessageType(byte[] headerBuf, CancellationToken ct)
    {
        await ReadExactAsync(headerBuf, ct).ConfigureAwait(false);

        short netType = BitConverter.ToInt16(headerBuf, 0);
        var msgType = (RpcMessageType)unchecked((ushort)IPAddress.NetworkToHostOrder(netType));

        return msgType;
    }

    private async Task<byte[]> ReadBodyForMessageAsync(RpcMessageType msgType, CancellationToken ct)
    {
        switch (msgType)
        {
            case RpcMessageType.IdSync:
                byte[] buffer = new byte[sizeof(int)];
                await ReadExactAsync(buffer, ct).ConfigureAwait(false);
                return buffer;
            case RpcMessageType.Ping:
                return Array.Empty<byte>();
            case RpcMessageType.StartSimulation:
                byte[] sizeBuffer = new byte[sizeof(int)];
                await ReadExactAsync(sizeBuffer, ct).ConfigureAwait(false);

                int jsonSize = BinaryPrimitives.ReadInt32BigEndian(sizeBuffer);
                if (jsonSize < 0)
                {
                    throw new InvalidDataException($"Invalid negative JSON payload size: {jsonSize}");
                }

                if (jsonSize == 0)
                {
                    return Array.Empty<byte>();
                }

                byte[] jsonBuffer = new byte[jsonSize];
                await ReadExactAsync(jsonBuffer, ct).ConfigureAwait(false);
                return jsonBuffer;
            case RpcMessageType.SimulationResponse:
                // Read 4-byte length prefix in network byte order (htonl / ntohl equivalent)
                byte[] lengthBuf = new byte[sizeof(int)];
                await ReadExactAsync(lengthBuf, ct).ConfigureAwait(false);

                int netLength = BitConverter.ToInt32(lengthBuf, 0);
                int payloadLength = IPAddress.NetworkToHostOrder(netLength);

                if (payloadLength < 0)
                    throw new InvalidOperationException($"Invalid negative JSON payload length: {payloadLength}");

                if (payloadLength == 0)
                    return Array.Empty<byte>();

                byte[] payloadBuf = new byte[payloadLength];
                await ReadExactAsync(payloadBuf, ct).ConfigureAwait(false);
                return payloadBuf;

            default:
                Debug.LogError($"Unhandled RPC message type: {msgType} ({(ushort)msgType})");
                // TODO CFE-1: better cleanup (socket buffer, cancellation token) and resilience on error
                throw new NotSupportedException($"Unhandled RPC message type: {msgType} ({(ushort)msgType})");
        }
    }

    private async Task ReadExactAsync(byte[] buffer, CancellationToken ct)
    {
        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int read = await _stream.ReadAsync(buffer, totalRead, buffer.Length - totalRead, ct)
                .ConfigureAwait(false);

            if (read == 0)
                throw new SocketException((int)SocketError.ConnectionReset);

            totalRead += read;
        }
    }

    private void Cleanup()
    {
        _cancelTokenSrc?.Cancel();
        _stream?.Close();
        _client?.Close();
        _cancelTokenSrc?.Dispose();

        _stream = null;
        _client = null;
        _cancelTokenSrc = null;
    }
}
