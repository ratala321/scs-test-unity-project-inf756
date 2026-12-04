using Assets.Scripts.Server;
using Assets.Scripts.Server.Gameplay;
using Assets.Scripts.Server.Gameplay.Mouse;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class PingClient : MonoBehaviour
{
    [SerializeField] private string host = "127.0.0.1";
    [SerializeField] private int port = 80;

    private TcpClient _client;
    private NetworkStream _stream;
    private CancellationTokenSource _cancelTokenSrc;

    async void Start()
    {
        _cancelTokenSrc = new CancellationTokenSource();
        try
        {
            await ConnectAsync(_cancelTokenSrc.Token);
            await SendPingAsync(_cancelTokenSrc.Token);
        }
        catch (Exception ex)
        {
            Debug.LogError($"TCP error: {ex.Message}");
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

    public async Task SendPingAsync(CancellationToken ct)
    {
        if (_stream == null || _client == null || !_client.Connected)
            throw new InvalidOperationException("Not connected to server.");

        // Equivalent to htons((uint16_t)RpcMessageType::ping)
        short netPingType = IPAddress.HostToNetworkOrder((short)RpcMessageType.Ping);
        byte[] pingHeader = BitConverter.GetBytes(netPingType);

        await _stream.WriteAsync(pingHeader, 0, pingHeader.Length, ct);
        await _stream.FlushAsync(ct);

        byte[] responseHeader = new byte[sizeof(RpcMessageType)];
        int totalRead = 0;
        while (totalRead < responseHeader.Length)
        {
            int read = await _stream.ReadAsync(
                responseHeader,
                totalRead,
                responseHeader.Length - totalRead,
                ct);

            if (read == 0)
                throw new SocketException((int)SocketError.ConnectionReset);

            totalRead += read;
        }

        // Equivalent to ntohs(...)
        short netResponseType = BitConverter.ToInt16(responseHeader, 0);
        ushort responseType = unchecked((ushort)IPAddress.NetworkToHostOrder(netResponseType));
        Debug.Log($"Received RPC response: {(RpcMessageType)responseType} ({responseType})");
    }

    private void Cleanup()
    {
        _cancelTokenSrc?.Cancel();
        _stream?.Close();
        _client?.Close();
        _cancelTokenSrc?.Dispose();
    }
}
