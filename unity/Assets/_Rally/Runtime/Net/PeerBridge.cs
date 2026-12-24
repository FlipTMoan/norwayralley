using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Net
{
    /// <summary>One event from peer.jslib: <c>{ ev, id?, label?, code?, host?, type?, message?, metadata?, msg?, local?, remote? }</c>.</summary>
    public sealed class PeerEvent
    {
        public string Ev;              // open | error | connection | conn-open | data | close | disconnected | path | server (room.jslib: Type, Msg)
        public string Id;              // peer id ('nrr-CODE' for a host seen from a guest)
        public string Label;           // "" = state channel, "ctl" = reliable channel
        public string Code;
        public bool Host;
        public string Type;            // PeerJS error type (unavailable-id, peer-unavailable, …) or the ICE candidate type for 'path'
        public string Message;
        public string Local, Remote;   // 'path': selected candidate addresses
        public Dictionary<string, object> Metadata;
        public Dictionary<string, object> Msg;
        /// <summary>'data': the message's length as JSON; one over MessageCheck.MaxBytesLong comes without <see cref="Msg"/>.</summary>
        public int Bytes;
    }

    /// <summary>
    /// The C# side of <c>Plugins/WebGL/peer.jslib</c>: DllImport wrappers plus the MonoBehaviour named
    /// "Net" that the jslib targets with <c>SendMessage('Net', 'OnPeerEvent', json)</c>. Its Update raises
    /// <see cref="Tick"/> with the clock in ms so sessions run heartbeats and retransmits without their own
    /// MonoBehaviour. Outside the web build every call is a no-op that logs once, so the editor runs
    /// single-player without a stub server.
    /// </summary>
    public sealed class PeerBridge : MonoBehaviour
    {
        public const string GameObjectName = "Net";
        public const string Ctl = "ctl";
        public static event Action<PeerEvent> Event;
        public static event Action<double> Tick;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int RallyPeerAvailable();
        [DllImport("__Internal")] static extern void RallyPeerHost(string code, string iceJson);
        [DllImport("__Internal")] static extern void RallyPeerJoin(string code, string metadataJson, string iceJson);
        [DllImport("__Internal")] static extern int RallyPeerSend(string id, string json, string label);
        [DllImport("__Internal")] static extern int RallyPeerIsOpen(string id, string label);
        [DllImport("__Internal")] static extern void RallyPeerBroadcast(string json, string exceptId, string label);
        [DllImport("__Internal")] static extern void RallyPeerDisconnect(string id);
        [DllImport("__Internal")] static extern void RallyPeerClose();
        [DllImport("__Internal")] static extern void RallyRoomConnect(int game, string only);
        [DllImport("__Internal")] static extern string RallyRoomUrl();
        [DllImport("__Internal")] static extern void RallyRoomAllow(int yes);
        [DllImport("__Internal")] static extern int RallyRoomSend(string json);
        [DllImport("__Internal")] static extern void RallyRoomCall(string id);
        [DllImport("__Internal")] static extern void RallyRoomClose();
        [DllImport("__Internal")] static extern string RallyTakeInvite();
        [DllImport("__Internal")] static extern string RallySessionGet(string key);
        [DllImport("__Internal")] static extern void RallySessionSet(string key, string value);
        [DllImport("__Internal")] static extern void RallyReloadFresh();
        [DllImport("__Internal")] static extern void RallyRandomBytes(byte[] into, int n);
        public static bool Available => RallyPeerAvailable() != 0;
#else
        static bool warned;
        static void Warn() { if (!warned) { warned = true; RallyLog.Info("friends: PeerJS rooms only work in the web build; no-op here"); } }
        static void RallyPeerHost(string code, string iceJson) => Warn();
        static void RallyPeerJoin(string code, string metadataJson, string iceJson) { if (Joined != null) Joined(code); else Warn(); }
        static int RallyPeerSend(string id, string json, string label) { Warn(); return 0; }
        static int RallyPeerIsOpen(string id, string label) => 0;
        static void RallyPeerBroadcast(string json, string exceptId, string label) => Warn();
        static void RallyPeerDisconnect(string id) => Warn();
        static void RallyPeerClose() => Warn();
        static void RallyRoomConnect(int game, string only) { if (RoomConnected != null) RoomConnected(only); else Raise(new PeerEvent { Ev = "server", Type = "none", Label = "" }); }
        static string RallyRoomUrl() => "ws://test/ws";
        static void RallyRoomAllow(int yes) { }
        static int RallyRoomSend(string json) { RoomSent?.Invoke(json); return 0; }
        static void RallyRoomCall(string id) => RoomCalled?.Invoke(id);
        static void RallyRoomClose() { }
        static string RallyTakeInvite() => null;
        static string RallySessionGet(string key) => null;
        static void RallySessionSet(string key, string value) => Stored?.Invoke(value);
        static void RallyReloadFresh() { }
        static void RallyRandomBytes(byte[] into, int n) { using var r = System.Security.Cryptography.RandomNumberGenerator.Create(); r.GetBytes(into); }
        /// <summary>Tests: what the page would be asked to do, and what it would report.</summary>
        public static event Action<string> RoomConnected, Joined, Stored;
        public static void Raise(PeerEvent e) => Event?.Invoke(e);
        public static void RaiseTick(double ms) => Tick?.Invoke(ms);
        public static event Action<string> RoomSent;
        public static event Action<string> RoomCalled;
        public static bool Available => false;
#endif

        /// <summary>Create the "Net" receiver once (the jslib finds it by name).</summary>
        public static PeerBridge Ensure()
        {
            var existing = GameObject.Find(GameObjectName);
            if (existing != null && existing.TryGetComponent<PeerBridge>(out var bridge)) return bridge;
            var go = existing != null ? existing : new GameObject(GameObjectName);
            DontDestroyOnLoad(go);
            return go.AddComponent<PeerBridge>();
        }

        public static double NowMs => Time.realtimeSinceStartupAsDouble * 1000;

        public static void Host(string code) => RallyPeerHost(code, IceConfig.ToJson());
        /// <param name="player">this browser's own random id</param><param name="pass">from the host's hello, on a rejoin</param>
        public static void Join(string code, string name, string kind, string player = null, string pass = null)
        {
            var about = new Dictionary<string, object> { { "name", name }, { "kind", kind }, { "ctl", true } };
            if (player != null) about["player"] = player;
            if (pass != null) about["pass"] = pass;
            RallyPeerJoin(code, Json.Stringify(about), IceConfig.ToJson());
        }
        public static bool Send(string id, Dictionary<string, object> msg, string label = "") => RallyPeerSend(id, Json.Stringify(msg), label ?? "") != 0;
        public static bool IsOpen(string id, string label = "") => RallyPeerIsOpen(id, label ?? "") != 0;
        public static void Broadcast(Dictionary<string, object> msg, string exceptId, string label = "") => RallyPeerBroadcast(Json.Stringify(msg), exceptId ?? "", label ?? "");
        public static void Disconnect(string id) => RallyPeerDisconnect(id);
        public static void Close() => RallyPeerClose();

        // The room server (room.jslib, Session.Server.cs).
        /// <param name="only">connect to this address or to none (null: whichever is found)</param>
        public static void RoomConnect(int game, string only = null) => RallyRoomConnect(game, only ?? "");
        /// <summary>The address of the room server that answered, null for none.</summary>
        public static string RoomUrl => RallyRoomUrl();
        public static void RoomAllow(bool yes) => RallyRoomAllow(yes ? 1 : 0);
        public static bool RoomSend(Dictionary<string, object> msg) => RallyRoomSend(Json.Stringify(msg)) != 0;
        public static void RoomCall(string id) => RallyRoomCall(id);
        public static void RoomClose() => RallyRoomClose();
        /// <summary>The ticket of the invite link this page was opened with, once; null for none.</summary>
        public static string TakeInvite() => RallyTakeInvite();
        /// <summary>This tab's storage, which a reload keeps and another tab does not see.</summary>
        public static string SessionGet(string key) => RallySessionGet(key);
        public static void SessionSet(string key, string value) => RallySessionSet(key, value ?? "");
        public static void ReloadFresh() => RallyReloadFresh();

        /// <summary>Random bytes nobody can guess (the browser's crypto), for codes and passes.</summary>
        public static byte[] RandomBytes(int n) { var b = new byte[n]; RallyRandomBytes(b, n); return b; }

        void Update() => Tick?.Invoke(NowMs);

        /// <summary>Called by the jslib through SendMessage; the JSON is parsed here and dispatched as a typed event.</summary>
        public void OnPeerEvent(string json)
        {
            PeerEvent e;
            try
            {
                var o = Json.ParseObject(json);
                e = new PeerEvent
                {
                    Ev = o.Str("ev"), Id = o.Str("id"), Label = o.Str("label") ?? "", Code = o.Str("code"), Host = o.Get("host") is bool b && b,
                    Type = o.Str("type"), Message = o.Str("message"), Local = o.Str("local"), Remote = o.Str("remote"),
                    Metadata = o.Obj("metadata"), Msg = o.Obj("msg"), Bytes = (int)o.Num("bytes", 0),
                };
            }
            catch (Exception ex)
            {
                // room.jslib and peer.jslib hand on only what can be read, so this is a mistake of ours; the text itself may be a stranger's and stays out of the log.
                RallyLog.Warn($"friends: a peer event of {json.Length} characters could not be read ({ex.GetType().Name})");
                return;
            }
            Event?.Invoke(e);
        }
    }

    /// <summary>What <see cref="Session"/> needs from the wire, so tests can drive it with a fake that drops packets.</summary>
    public interface IPeerTransport
    {
        /// <summary>Deliver on the channel (<c>""</c> state or <see cref="PeerBridge.Ctl"/>); false when it is not open.</summary>
        bool Send(string id, Dictionary<string, object> msg, string label);
        bool IsOpen(string id, string label);
        void Disconnect(string id);
        void Close();
    }

    public sealed class JslibTransport : IPeerTransport
    {
        public bool Send(string id, Dictionary<string, object> msg, string label) => PeerBridge.Send(id, msg, label);
        public bool IsOpen(string id, string label) => PeerBridge.IsOpen(id, label);
        public void Disconnect(string id) => PeerBridge.Disconnect(id);
        public void Close() => PeerBridge.Close();
    }
}
