// Pont WebSocket ↔ DuelRelay : chaque connexion devient un IPeerLink.
// Les envois sont mis en file (Channel) et écrits par une seule tâche,
// pour que le relais (qui appelle Send sous son verrou) ne bloque jamais.
using System;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Gomies.Online;
using Microsoft.Extensions.Logging;

namespace Gomies.ServerHost
{
    public sealed class WebSocketPeer : IPeerLink
    {
        /// <summary>Taille max d'un paquet reçu (un rapport de fin complet tient largement).</summary>
        public const int MaxMessageBytes = 256 * 1024;
        const int MaxQueued = 512;

        static int _seq;
        readonly WebSocket _ws;
        readonly Channel<byte[]> _out = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(MaxQueued) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        readonly CancellationTokenSource _cts = new CancellationTokenSource();
        string _closeReason;

        public string Id { get; }

        public WebSocketPeer(WebSocket ws, string remote)
        {
            _ws = ws;
            Id = "ws" + Interlocked.Increment(ref _seq) + "@" + remote;
        }

        public void Send(byte[] data)
        {
            if (data == null || _closeReason != null) return;
            _out.Writer.TryWrite(data);
        }

        public void Close(string reason)
        {
            if (_closeReason != null) return;
            _closeReason = reason ?? "fermé";
            _out.Writer.TryComplete();
        }

        /// <summary>Lit la connexion jusqu'à sa fin ; rend la raison de fermeture.</summary>
        public async Task<string> Run(IRelayEndpoint relay, ILogger log, CancellationToken aborted)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(aborted, _cts.Token);
            var writer = WriteLoop(linked.Token);
            var buffer = new byte[16 * 1024];
            string reason = "déconnecté";
            relay.OnConnected(this);
            try
            {
                while (_ws.State == WebSocketState.Open && _closeReason == null)
                {
                    var msg = await ReadMessage(buffer, linked.Token);
                    if (msg == null) break;
                    relay.OnReceived(this, msg);
                }
                if (_closeReason != null) reason = _closeReason;
            }
            catch (OperationCanceledException) { reason = _closeReason ?? "arrêt du serveur"; }
            catch (WebSocketException e) { reason = "réseau : " + e.WebSocketErrorCode; }
            catch (InvalidOperationException e) { reason = e.Message; }
            finally
            {
                relay.OnDisconnected(this, reason);
                Close(reason);
                try { await writer; } catch (Exception e) { log.LogDebug(e, "écriture {Peer}", Id); }
                _cts.Cancel();
            }
            return reason;
        }

        async Task<byte[]> ReadMessage(byte[] buffer, CancellationToken ct)
        {
            int total = 0;
            byte[] acc = null;
            while (true)
            {
                var r = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                if (r.MessageType == WebSocketMessageType.Close) return null;
                if (r.MessageType != WebSocketMessageType.Binary) { Close("binaire attendu"); return null; }
                if (total + r.Count > MaxMessageBytes) { Close("paquet trop gros"); return null; }
                if (acc == null && r.EndOfMessage)
                {
                    var one = new byte[r.Count];
                    Buffer.BlockCopy(buffer, 0, one, 0, r.Count);
                    return one;
                }
                acc ??= new byte[MaxMessageBytes];
                Buffer.BlockCopy(buffer, 0, acc, total, r.Count);
                total += r.Count;
                if (r.EndOfMessage)
                {
                    var msg = new byte[total];
                    Buffer.BlockCopy(acc, 0, msg, 0, total);
                    return msg;
                }
            }
        }

        async Task WriteLoop(CancellationToken ct)
        {
            try
            {
                await foreach (var data in _out.Reader.ReadAllAsync(ct))
                {
                    if (_ws.State != WebSocketState.Open) break;
                    await _ws.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            if (_ws.State == WebSocketState.Open || _ws.State == WebSocketState.CloseReceived)
            {
                using var t = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, Trim(_closeReason), t.Token); }
                catch (Exception) { /* client déjà parti */ }
            }
        }

        static string Trim(string s)
        {
            s ??= "";
            // la raison de fermeture WebSocket est limitée à 123 octets UTF-8
            while (System.Text.Encoding.UTF8.GetByteCount(s) > 120) s = s.Substring(0, s.Length - 1);
            return s;
        }
    }
}
