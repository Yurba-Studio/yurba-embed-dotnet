// The C# API of YurbaEmbed: a page as a view you update every frame, with events and C# functions for the page.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Yurba.Embed
{
    public sealed class Settings
    {
        // false: the JavaScript interpreter only
        public bool Jit = true;
        // false: no network; pages get only served folders, the resource handler and local files
        public bool Network = true;
        // the HTTP disk cache; null: none
        public string CacheDir;
        // localStorage, IndexedDB and compiled scripts; null: in memory only
        public string StorageDir;
        // the GPU to draw on (DXGI adapter LUID); 0: the default one
        public ulong AdapterLuid;

        internal string ToJson()
        {
            var o = new Dictionary<string, object>
            {
                { "jit", Jit },
                { "network", Network },
            };

            if (!string.IsNullOrEmpty(CacheDir)) o["cache_dir"] = CacheDir;
            if (!string.IsNullOrEmpty(StorageDir)) o["storage_dir"] = StorageDir;
            if (AdapterLuid != 0) o["adapter_luid"] = "0x" + AdapterLuid.ToString("x");

            return Json.Serialize(o);
        }
    }

    public static class YurbaEmbed
    {
        // Once, before any view. False if the engine can't start or the DLL is of another version.
        public static bool Initialize(Settings settings = null)
        {
            if (NativeApi.ye_api_version() != NativeApi.ApiVersion) return false;

            return NativeApi.ye_initialize(NativeApi.Utf8((settings ?? new Settings()).ToJson())) != 0;
        }

        // after every view is disposed
        public static void Shutdown() => NativeApi.ye_shutdown();

        public static ulong AdapterLuid => NativeApi.ye_adapter_luid();
        public static ulong TextureAdapterLuid(IntPtr d3d11Texture) => NativeApi.ye_texture_adapter_luid(d3d11Texture);
    }

    public enum ConsoleLevel
    {
        Log = 0,
        Info = 1,
        Warn = 2,
        Error = 3,
        Debug = 4,
    }

    // yurba.request(type, data) from the page. Answer once, now or later, from any thread.
    public sealed class PageRequest
    {
        readonly View view;
        public ulong Id { get; }
        public string Type { get; }
        public Json Data { get; }
        // "https://host" of the page that asked: the view's own page or a frame in it; "" for a page without one
        public string Origin { get; }

        internal PageRequest(View view, ulong id, string type, Json data, string origin)
        {
            this.view = view;
            Id = id;
            Type = type;
            Data = data;
            Origin = origin;
        }

        // the page's promise resolves to this value (see Json.Serialize)
        public void Respond(object result = null) => view.Answer(Id, result == null ? null : Json.Serialize(result));

        // the page's promise rejects with Error(message)
        public void Reject(string message) => view.Fail(Id, message);
    }

    // <input type=file> asks for files. Answer once, now or later, from any thread.
    public sealed class FileRequest
    {
        readonly View view;
        public ulong Id { get; }
        public bool Multiple { get; }
        public bool Directory { get; }
        // the input's accept attribute
        public string Accept { get; }
        // accept as a file dialog filter ("*.png;*.jpg"); empty: any file
        public string Patterns { get; }

        internal FileRequest(View view, ulong id, Json data)
        {
            this.view = view;
            Id = id;
            Multiple = data["multiple"].AsBool();
            Directory = data["directory"].AsBool();
            Accept = data["accept"].AsString("");
            Patterns = data["patterns"].AsString("");
        }

        public void Answer(IEnumerable<string> paths) => view.AnswerFiles(Id, paths);
        public void Cancel() => view.AnswerFiles(Id, null);
    }

    // Use a view from one thread: the one that calls Update, where its events are raised and C# functions run.
    // PageRequest and FileRequest answers may come from any thread.
    public sealed class View : IDisposable
    {
        IntPtr handle;
        readonly object sync = new object();
        readonly Dictionary<string, Func<Json, object>> natives = new Dictionary<string, Func<Json, object>>();
        Func<string, Resource?> resourceHandler;
        NativeApi.ResourceHandler resourceThunk;   // kept alive while the DLL holds it
        GCHandle self;

        // yurba.send(type, data); EventOrigin tells who sent it
        public event Action<string, Json> MessageReceived;
        // yurba.request(type, data), except yurba.native calls; without a handler the page's promise rejects
        public event Action<PageRequest> RequestReceived;
        // url, error ("" on success)
        public event Action<string, string> Loaded;
        public event Action<string> TitleChanged;
        public event Action<string> CursorChanged;
        public event Action<ConsoleLevel, string> ConsoleMessage;
        // a navigation outside SetNavigation's prefixes, for example to open it in a browser
        public event Action<string> NavigationRefused;
        // window.print()
        public event Action PrintRequested;
        // <input type=file>; without a handler the page gets no files
        public event Action<FileRequest> FilesRequested;

        // device pixels; scale: device pixels per CSS pixel. YurbaEmbed.Initialize must come first.
        public View(int width, int height, float scale = 1f, bool transparent = true)
        {
            handle = NativeApi.ye_view_create(width, height, scale, transparent ? 1 : 0);
            if (handle == IntPtr.Zero) throw new InvalidOperationException("YurbaEmbed: the view couldn't be created (call YurbaEmbed.Initialize first)");
        }

        public IntPtr Handle => handle;
        public bool IsDisposed => handle == IntPtr.Zero;

        public void Load(string url) => NativeApi.ye_view_load(Live(), NativeApi.Utf8(url));
        public void LoadHtml(string html, string baseUrl = null) => NativeApi.ye_view_load_html(Live(), NativeApi.Utf8(html), NativeApi.Utf8(baseUrl));
        // scale 0: keep
        public void Resize(int width, int height, float scale = 0) => NativeApi.ye_view_resize(Live(), width, height, scale);
        public int Width => NativeApi.ye_view_width(Live());
        public int Height => NativeApi.ye_view_height(Live());
        public bool Loading => NativeApi.ye_view_loading(Live()) != 0;
        public string Url => NativeApi.FromUtf8(NativeApi.ye_view_url(Live()));
        public string Title => NativeApi.FromUtf8(NativeApi.ye_view_title(Live()));

        // Serves a folder under a URL prefix, such as "https://ui.game/"; a URL ending in "/" reads index.html.
        public void ServeFolder(string urlPrefix, string folder) => NativeApi.ye_view_serve_folder(Live(), NativeApi.Utf8(urlPrefix), NativeApi.Utf8(folder));

        // Runs on worker threads, before served folders; null falls back to them.
        public void SetResourceHandler(Func<string, Resource?> handler)
        {
            resourceHandler = handler;
            if (handler == null)
            {
                NativeApi.ye_view_set_resource_handler(Live(), null, IntPtr.Zero);
                return;
            }

            if (!self.IsAllocated) self = GCHandle.Alloc(this, GCHandleType.Weak);
            resourceThunk = OnResource;
            NativeApi.ye_view_set_resource_handler(Live(), resourceThunk, GCHandle.ToIntPtr(self));
        }

        [MonoPInvokeCallback(typeof(NativeApi.ResourceHandler))]
        static int OnResource(IntPtr url, IntPtr resource, IntPtr user)
        {
            try
            {
                var view = GCHandle.FromIntPtr(user).Target as View;
                var handler = view != null ? view.resourceHandler : null;
                if (handler == null) return 0;

                Resource? r = handler(NativeApi.FromUtf8(url));
                if (r == null) return 0;

                byte[] data = r.Value.Data ?? new byte[0];

                NativeApi.ye_resource_set(resource, data, data.Length, NativeApi.Utf8(r.Value.Mime ?? "application/octet-stream"));
                return 1;
            }
            catch
            {
                return 0;
            }
        }

        // yurba.native.<name>(...) in the page calls these and returns a promise.
        // The result is serialized with Json.Serialize; a returned Task is awaited; an exception rejects the promise
        // with its message. args is the array of the call's arguments (Uint8Array arrives as {"$bytes"}: AsBytes()).
        public void Expose(string name, Func<Json, object> handler) => Add(name, handler);
        public void Expose(string name, Action<Json> handler) =>
            Add(name, handler == null ? null : new Func<Json, object>(a =>
            {
                handler(a);
                return Json.Undefined;
            }));

        public void Expose(string name, Func<Json, Task> handler) =>
            Add(name, handler == null ? null : new Func<Json, object>(a => handler(a)));

        public void Expose(string name, Func<Json, Task<object>> handler) =>
            Add(name, handler == null ? null : new Func<Json, object>(a => handler(a)));

        // "inventory.*" removes every function under inventory
        public void Unexpose(string name)
        {
            lock (natives)
            {
                if (name.EndsWith(".*", StringComparison.Ordinal))
                {
                    string prefix = name.Substring(0, name.Length - 1);
                    var gone = new List<string>();
                    foreach (string k in natives.Keys)
                        if (k.StartsWith(prefix, StringComparison.Ordinal)) gone.Add(k);

                    foreach (string k in gone) natives.Remove(k);
                }
                else natives.Remove(name);
            }
        }

        void Add(string name, Func<Json, object> handler)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("a function needs a name", nameof(name));

            if (handler == null)
            {
                Unexpose(name);
                return;
            }

            lock (natives) natives[name] = handler;
        }

        // the input calls take view device pixels
        public void MouseMove(int x, int y) => NativeApi.ye_view_mouse_move(Live(), x, y);
        public void MouseDown(int x, int y, MouseButton b = MouseButton.Left) => NativeApi.ye_view_mouse_down(Live(), x, y, (int)b);
        public void MouseUp(int x, int y, MouseButton b = MouseButton.Left) => NativeApi.ye_view_mouse_up(Live(), x, y, (int)b);
        // CSS pixels; a wheel notch is about 100
        public void MouseWheel(int x, int y, float deltaY, float deltaX = 0) => NativeApi.ye_view_mouse_wheel(Live(), x, y, deltaY, deltaX);
        public void MouseLeave() => NativeApi.ye_view_mouse_leave(Live());
        // vk: Windows virtual key; key: KeyboardEvent.key, derived from vk if null. True: the page took the key.
        public bool KeyDown(int vk, string key = null, KeyMods mods = KeyMods.None) => NativeApi.ye_view_key_down(Live(), vk, NativeApi.Utf8(key), (int)mods) != 0;
        public void KeyUp(int vk, string key = null, KeyMods mods = KeyMods.None) => NativeApi.ye_view_key_up(Live(), vk, NativeApi.Utf8(key), (int)mods);
        public void Char(uint codePoint) => NativeApi.ye_view_char(Live(), codePoint);

        public void Text(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length)
                {
                    Char((uint)char.ConvertToUtf32(text[i], text[i + 1]));
                    i++;
                }
                else Char(text[i]);
            }
        }

        public void SetFocus(bool focused) => NativeApi.ye_view_set_focus(Live(), focused ? 1 : 0);
        // true if the page has something under the point; otherwise the click belongs to the game
        public bool HitTest(int x, int y) => NativeApi.ye_view_hit_test(Live(), x, y) != 0;

        // where to put the IME candidate window
        public bool CaretRect(out int x, out int y, out int width, out int height)
        {
            int[] r = new int[4];
            bool ok = NativeApi.ye_view_caret_rect(Live(), r) != 0;
            x = r[0];
            y = r[1];
            width = r[2];
            height = r[3];
            return ok;
        }

        // yurba.on(type, fn) gets data (see Json.Serialize)
        public void Send(string type, object data = null) => NativeApi.ye_view_send(Live(), NativeApi.Utf8(type), NativeApi.Utf8(data == null ? null : Json.Serialize(data)));
        // data already as JSON text
        public void SendJson(string type, string json) => NativeApi.ye_view_send(Live(), NativeApi.Utf8(type), NativeApi.Utf8(json));
        public void Eval(string script) => NativeApi.ye_view_eval(Live(), NativeApi.Utf8(script));

        // Collects the page's garbage and gives freed memory back to Windows, tens of ms: for a loading screen.
        public void TrimMemory() => NativeApi.ye_view_trim_memory(Live());

        // null allows every URL; refused ones raise NavigationRefused
        public void SetNavigation(IEnumerable<string> allowedPrefixes) =>
            NativeApi.ye_view_set_navigation(Live(), allowedPrefixes == null ? null : NativeApi.Utf8(Json.Serialize(allowedPrefixes)));

        // Runs timers, network, animations and layout, then raises this view's events. True if the picture changed.
        public bool Update()
        {
            bool changed = NativeApi.ye_view_update(Live()) != 0;
            Dispatch();
            return changed;
        }

        // how long Update may wait: 0 while anything moves
        public int IdleMs => NativeApi.ye_view_idle_ms(Live());
        // premultiplied BGRA, top row first, stride >= 4 * width
        public bool RenderBgra(IntPtr bgra, int stride) => NativeApi.ye_view_render_bgra(Live(), bgra, stride) != 0;
        // writes only what changed; rects: 4 ints per box; returns the box count, -1 on failure
        public int RenderBgraChanged(IntPtr bgra, int stride, int[] rects) =>
            NativeApi.ye_view_render_bgra_changed(Live(), bgra, stride, rects, rects != null ? rects.Length / 4 : 0);
        // a view-sized B8G8R8A8 ID3D11Texture2D, on its device's immediate-context thread
        public bool RenderD3D11(IntPtr texture) => NativeApi.ye_view_render_d3d11(Live(), texture) != 0;

        public void Dispose()
        {
            lock (sync)
            {
                if (handle != IntPtr.Zero)
                {
                    NativeApi.ye_view_destroy(handle);
                    handle = IntPtr.Zero;
                }
            }
            if (self.IsAllocated) self.Free();
            resourceHandler = null;
            resourceThunk = null;
        }

        // inside MessageReceived and RequestReceived handlers and C# functions: "https://host" of the page that sent
        // the message or call, to tell the view's own page from a frame in it; "" elsewhere
        public string EventOrigin { get; private set; } = "";

        void Dispatch()
        {
            NativeApi.ye_event raw;
            while (handle != IntPtr.Zero && NativeApi.ye_view_poll_event(handle, out raw) != 0)
            {
                string name = NativeApi.FromUtf8(raw.name);
                string data = NativeApi.FromUtf8(raw.data);

                EventOrigin = NativeApi.FromUtf8(NativeApi.ye_view_event_origin(handle)) ?? "";

                switch ((NativeEvent)raw.type)
                {
                    case NativeEvent.Message:
                        MessageReceived?.Invoke(name, Parse(data));
                        break;
                    case NativeEvent.Request:
                        if (name == "yurba.native") CallNative(raw.id, Parse(data));
                        else if (RequestReceived != null) RequestReceived(new PageRequest(this, raw.id, name, Parse(data), EventOrigin));
                        else Fail(raw.id, "no handler for the request \"" + name + "\"");
                        break;
                    case NativeEvent.Loaded: Loaded?.Invoke(name, data); break;
                    case NativeEvent.Title: TitleChanged?.Invoke(name); break;
                    case NativeEvent.Cursor: CursorChanged?.Invoke(name); break;
                    case NativeEvent.Console: ConsoleMessage?.Invoke((ConsoleLevel)raw.number, name); break;
                    case NativeEvent.Navigate: NavigationRefused?.Invoke(name); break;
                    case NativeEvent.Print: PrintRequested?.Invoke(); break;
                    case NativeEvent.ChooseFiles:
                        if (FilesRequested != null) FilesRequested(new FileRequest(this, raw.id, Parse(data)));
                        else AnswerFiles(raw.id, null);
                        break;
                }
            }
            EventOrigin = "";
        }

        static Json Parse(string json)
        {
            try { return Json.Parse(json); }
            catch (FormatException) { return Json.Of(json); }
        }

        void CallNative(ulong id, Json call)
        {
            string name = call["name"].AsString("");
            Func<Json, object> handler;
            lock (natives) natives.TryGetValue(name, out handler);

            if (handler == null)
            {
                Fail(id, "yurba.native." + name + " is not a function");
                return;
            }

            object result;
            try
            {
                Json args = call["args"];
                result = handler(args.Kind == JsonKind.Array ? args : Json.Parse("[]"));
            }
            catch (Exception e)
            {
                Fail(id, MessageOf(e));
                return;
            }

            var task = result as Task;
            if (task == null)
            {
                AnswerValue(id, result);
                return;
            }

            task.ContinueWith(t =>
            {
                if (t.IsFaulted) Fail(id, MessageOf(t.Exception));
                else if (t.IsCanceled) Fail(id, "cancelled");
                else AnswerValue(id, ResultOf(t));
            }, TaskContinuationOptions.ExecuteSynchronously);
        }

        void AnswerValue(ulong id, object result)
        {
            string json;
            try { json = result is Json j && j.IsUndefined ? null : Json.Serialize(result); }
            catch (Exception e)
            {
                Fail(id, MessageOf(e));
                return;
            }

            Answer(id, json);
        }

        // a Task<T>'s result; Json.Undefined for a plain Task, including async methods' Task<VoidTaskResult>
        static object ResultOf(Task t)
        {
            for (Type type = t.GetType(); type != null && type != typeof(Task); type = type.BaseType)
            {
                if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(Task<>)) continue;
                if (type.GetGenericArguments()[0].Name == "VoidTaskResult") break;

                return type.GetProperty("Result").GetValue(t, null);
            }
            return Json.Undefined;
        }

        static string MessageOf(Exception e)
        {
            while (e is AggregateException a && a.InnerExceptions.Count == 1) e = a.InnerExceptions[0];
            return e.Message;
        }

        // The DLL queues answers from other threads; the lock keeps them away from a view being destroyed.
        internal void Answer(ulong id, string json)
        {
            lock (sync)
                if (handle != IntPtr.Zero) NativeApi.ye_view_respond(handle, id, NativeApi.Utf8(json));
        }

        internal void Fail(ulong id, string message)
        {
            lock (sync)
                if (handle != IntPtr.Zero) NativeApi.ye_view_reject(handle, id, NativeApi.Utf8(message ?? "error"));
        }

        internal void AnswerFiles(ulong id, IEnumerable<string> paths)
        {
            string json = Json.Serialize(paths ?? new string[0]);

            lock (sync)
                if (handle != IntPtr.Zero) NativeApi.ye_view_choose_files_answer(handle, id, NativeApi.Utf8(json));
        }

        IntPtr Live()
        {
            if (handle == IntPtr.Zero) throw new ObjectDisposedException("Yurba.Embed.View");
            return handle;
        }
    }
}
