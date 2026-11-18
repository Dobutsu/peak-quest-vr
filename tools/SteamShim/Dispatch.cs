using System;
using System.Collections.Generic;

namespace Steamworks
{
    /// <summary>
    /// Steamworks.NET's callbacks, managed: the backend posts results from any thread, <see cref="SteamAPI.RunCallbacks"/>
    /// delivers them on the game's thread (SteamManager.Update), to every registered <see cref="Callback{T}"/> of that
    /// type or to the <see cref="CallResult{T}"/> waiting for that call.
    /// </summary>
    public static class CallbackDispatcher
    {
        private static readonly object Gate = new object();
        private static readonly Queue<Action> Pending = new Queue<Action>();
        private static readonly Dictionary<Type, List<Callback>> Callbacks = new Dictionary<Type, List<Callback>>();
        private static readonly Dictionary<ulong, CallResult> CallResults = new Dictionary<ulong, CallResult>();
        private static ulong nextCall = 1;

        /// <summary>Where exceptions thrown by the game's handlers go (the host sets it to Debug.LogException)</summary>
        public static Action<Exception> ExceptionHandler = e => Console.Error.WriteLine(e);

        internal static void Register(Callback cb)
        {
            lock (Gate)
            {
                if (!Callbacks.TryGetValue(cb.GetCallbackType(), out var list))
                    Callbacks[cb.GetCallbackType()] = list = new List<Callback>();
                if (!list.Contains(cb)) list.Add(cb);
            }
        }

        internal static void Unregister(Callback cb)
        {
            lock (Gate)
            {
                if (Callbacks.TryGetValue(cb.GetCallbackType(), out var list)) list.Remove(cb);
            }
            cb.SetUnregistered();
        }

        internal static void Register(SteamAPICall_t call, CallResult cr)
        {
            lock (Gate) CallResults[(ulong)call] = cr;
        }

        internal static void Unregister(SteamAPICall_t call, CallResult cr)
        {
            lock (Gate)
            {
                if (CallResults.TryGetValue((ulong)call, out var current) && current == cr) CallResults.Remove((ulong)call);
            }
            cr.SetUnregistered();
        }

        /// <summary>A new API call handle, for a result posted later with <see cref="PostResult{T}"/></summary>
        public static SteamAPICall_t NewCall()
        {
            lock (Gate) return (SteamAPICall_t)nextCall++;
        }

        /// <summary>A callback for every registered <see cref="Callback{T}"/> (Steam's broadcast callbacks)</summary>
        public static void Post<T>(T value)
        {
            lock (Gate)
                Pending.Enqueue(() =>
                {
                    List<Callback> targets;
                    lock (Gate) targets = Callbacks.TryGetValue(typeof(T), out var list) ? new List<Callback>(list) : null;
                    if (targets == null) return;
                    foreach (var cb in targets) ((Callback<T>)cb).Run(value);
                });
        }

        /// <summary>The result of one API call, for the <see cref="CallResult{T}"/> set on it (if any)</summary>
        public static void PostResult<T>(SteamAPICall_t call, T value, bool ioFailure = false)
        {
            lock (Gate)
                Pending.Enqueue(() =>
                {
                    CallResult target;
                    lock (Gate)
                    {
                        if (!CallResults.TryGetValue((ulong)call, out target)) return;
                        CallResults.Remove((ulong)call);
                    }
                    if (target is CallResult<T> typed) typed.Run(call, value, ioFailure);
                });
        }

        /// <summary>Any work for the game's thread, in order with the callbacks</summary>
        public static void PostAction(Action action)
        {
            lock (Gate) Pending.Enqueue(action);
        }

        internal static void RunFrame()
        {
            while (true)
            {
                Action next;
                lock (Gate)
                {
                    if (Pending.Count == 0) return;
                    next = Pending.Dequeue();
                }
                try { next(); }
                catch (Exception e) { ExceptionHandler(e); }
            }
        }
    }

    public abstract class Callback
    {
        public abstract bool IsGameServer { get; }
        internal abstract Type GetCallbackType();
        internal abstract void SetUnregistered();
    }

    public sealed class Callback<T> : Callback, IDisposable
    {
        public delegate void DispatchDelegate(T param);

        private readonly bool gameServer;
        private bool registered, disposed;
        private DispatchDelegate func;

        public override bool IsGameServer => gameServer;

        public static Callback<T> Create(DispatchDelegate func) => new Callback<T>(func);

        public static Callback<T> CreateGameServer(DispatchDelegate func) => new Callback<T>(func, true);

        public Callback(DispatchDelegate func, bool bGameServer = false)
        {
            gameServer = bGameServer;
            Register(func);
        }

        ~Callback() => Dispose();

        public void Dispose()
        {
            if (disposed) return;
            GC.SuppressFinalize(this);
            if (registered) Unregister();
            disposed = true;
        }

        public void Register(DispatchDelegate func)
        {
            if (func == null) throw new Exception("Callback function must not be null.");
            if (registered) Unregister();
            this.func = func;
            CallbackDispatcher.Register(this);
            registered = true;
        }

        public void Unregister()
        {
            CallbackDispatcher.Unregister(this);
            registered = false;
        }

        internal override Type GetCallbackType() => typeof(T);

        internal override void SetUnregistered() => registered = false;

        internal void Run(T value)
        {
            try { func?.Invoke(value); }
            catch (Exception e) { CallbackDispatcher.ExceptionHandler(e); }
        }
    }

    public abstract class CallResult
    {
        internal abstract Type GetCallbackType();
        internal abstract void SetUnregistered();
    }

    public sealed class CallResult<T> : CallResult, IDisposable
    {
        public delegate void APIDispatchDelegate(T param, bool bIOFailure);

        private SteamAPICall_t handle = SteamAPICall_t.Invalid;
        private bool disposed;
        private APIDispatchDelegate func;

        public SteamAPICall_t Handle => handle;

        public static CallResult<T> Create(APIDispatchDelegate func = null) => new CallResult<T>(func);

        public CallResult(APIDispatchDelegate func = null) => this.func = func;

        ~CallResult() => Dispose();

        public void Dispose()
        {
            if (disposed) return;
            GC.SuppressFinalize(this);
            Cancel();
            disposed = true;
        }

        public void Set(SteamAPICall_t hAPICall, APIDispatchDelegate func = null)
        {
            if (func != null) this.func = func;
            if (this.func == null)
                throw new Exception("CallResult function was null, you must either set it in the CallResult Constructor or via Set()");
            if (handle != SteamAPICall_t.Invalid) CallbackDispatcher.Unregister(handle, this);
            handle = hAPICall;
            if (hAPICall != SteamAPICall_t.Invalid) CallbackDispatcher.Register(hAPICall, this);
        }

        public bool IsActive() => handle != SteamAPICall_t.Invalid;

        public void Cancel()
        {
            if (IsActive()) CallbackDispatcher.Unregister(handle, this);
        }

        internal override Type GetCallbackType() => typeof(T);

        internal override void SetUnregistered() => handle = SteamAPICall_t.Invalid;

        internal void Run(SteamAPICall_t call, T value, bool ioFailure)
        {
            if (call != handle) return;
            // done before the handler runs: it may Set a new call on this CallResult
            handle = SteamAPICall_t.Invalid;
            try { func?.Invoke(value, ioFailure); }
            catch (Exception e) { CallbackDispatcher.ExceptionHandler(e); }
        }
    }
}
