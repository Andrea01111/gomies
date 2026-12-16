// ============================================================
// GOMIES — Transport WebSocket (System.Net.WebSockets) du duel.
// La réception tourne sur un fil de fond et remplit une file ; Poll()
// la vide sur le fil principal. Messages binaires (PacketCodec).
// Non disponible en WebGL (le jeu vise Android/iOS).
// ============================================================
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace Gomies.Online
{
    public sealed class WebSocketTransport : INetTransport
    {
        const int MaxMessage = 64 * 1024;

        ClientWebSocket _ws;
        CancellationTokenSource _cts;
        readonly ConcurrentQueue<byte[]> _inbox = new ConcurrentQueue<byte[]>();
        readonly ConcurrentQueue<byte[]> _outbox = new ConcurrentQueue<byte[]>();
        string _closed;
        int _sending;

        public bool Connected => _ws != null && _ws.State == WebSocketState.Open && _closed == null;
        public event Action<byte[]> Received;
        public event Action<string> Closed;

        public async Task Connect(string url, CancellationToken ct)
        {
            Teardown();
            _closed = null;
            _ws = new ClientWebSocket();
            _ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
            _cts = new CancellationTokenSource();
            await _ws.ConnectAsync(new Uri(url), ct);
            var ws = _ws;
            var token = _cts.Token;
            _ = Task.Run(() => ReceiveLoop(ws, token));
        }

        async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
        {
            var buf = new byte[8192];
            using var ms = new MemoryStream();
            try
            {
                while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                    if (r.MessageType == WebSocketMessageType.Close) { _closed = "fermé par le serveur"; break; }
                    ms.Write(buf, 0, r.Count);
                    if (ms.Length > MaxMessage) { _closed = "message trop long"; break; }
                    if (!r.EndOfMessage) continue;
                    _inbox.Enqueue(ms.ToArray());
                    ms.SetLength(0);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { _closed = e.Message; }
            if (_closed == null && !ct.IsCancellationRequested) _closed = "connexion perdue";
        }

        public void Send(byte[] data)
        {
            if (!Connected) return;
            _outbox.Enqueue(data);
            if (Interlocked.Exchange(ref _sending, 1) == 0) _ = Flush(_ws, _cts.Token);
        }

        // un seul SendAsync à la fois (exigence de ClientWebSocket)
        async Task Flush(ClientWebSocket ws, CancellationToken ct)
        {
            try
            {
                while (_outbox.TryDequeue(out var d))
                    await ws.SendAsync(new ArraySegment<byte>(d), WebSocketMessageType.Binary, true, ct);
            }
            catch (Exception e) { _closed ??= e.Message; }
            finally
            {
                Interlocked.Exchange(ref _sending, 0);
                if (!_outbox.IsEmpty && _closed == null && Interlocked.Exchange(ref _sending, 1) == 0) _ = Flush(ws, ct);
            }
        }

        public void Poll()
        {
            while (_inbox.TryDequeue(out var d)) Received?.Invoke(d);
            if (_closed != null && _ws != null)
            {
                var why = _closed;
                Teardown();
                Closed?.Invoke(why);
            }
        }

        public void Close(string reason)
        {
            if (_ws == null) return;
            var ws = _ws;
            try
            {
                if (ws.State == WebSocketState.Open)
                    _ = ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, reason ?? "", CancellationToken.None);
            }
            catch (Exception) { /* déjà fermé */ }
            Teardown();
        }

        void Teardown()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            _ws?.Dispose();
            _ws = null;
            while (_outbox.TryDequeue(out _)) { }
        }

        public void Dispose() => Close("dispose");
    }
}
