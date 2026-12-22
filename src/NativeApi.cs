// The C API of yurba-embed.dll. Strings cross as UTF-8 by hand, so the same code runs on Mono, IL2CPP and .NET.
// Programs use View (View.cs); this layer is for what it does not cover.
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Yurba.Embed
{
    // ye_event.type
    enum NativeEvent
    {
        Message = 1,       // name = type, data = JSON
        Request = 2,       // id, name = type, data = JSON
        Loaded = 3,        // name = URL, data = the error, empty on success
        Title = 4,
        Cursor = 5,
        Console = 6,       // number = level
        Navigate = 7,      // name = the refused URL
        Print = 8,
        ChooseFiles = 9,   // id, data = {multiple, directory, accept, patterns}
    }

    [Flags]
    public enum KeyMods
    {
        None = 0,
        Ctrl = 1,
        Shift = 2,
        Alt = 4,
    }

    public enum MouseButton
    {
        Left = 0,
        Middle = 1,
        Right = 2,
    }

    public struct Resource
    {
        public byte[] Data;
        public string Mime;

        public Resource(byte[] data, string mime)
        {
            Data = data;
            Mime = mime;
        }
    }

    // Unity's IL2CPP finds native callbacks by this attribute's name, so the library needs no Unity assembly.
    [AttributeUsage(AttributeTargets.Method)]
    sealed class MonoPInvokeCallbackAttribute : Attribute
    {
        public MonoPInvokeCallbackAttribute(Type type) { }
    }

    public static class NativeApi
    {
        const string Dll = "yurba-embed";
        public const int ApiVersion = 6;

        [StructLayout(LayoutKind.Sequential)]
        public struct ye_event
        {
            public int type;
            public int number;
            public ulong id;
            public IntPtr name;
            public IntPtr data;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int ResourceHandler(IntPtr url, IntPtr resource, IntPtr user);

        // any thread; must not call the view
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void WakeHandler(IntPtr user);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_api_version();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_initialize(byte[] settings_json);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_shutdown();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern ulong ye_adapter_luid();

        // the engine's ID3D11Device with a reference (Release it); its immediate context only between ye_device_enter and ye_device_leave
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr ye_d3d_device();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_device_enter();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_device_leave();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern ulong ye_texture_adapter_luid(IntPtr d3d11_texture);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr ye_view_create(int width, int height, float scale, int transparent);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_destroy(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_load(IntPtr v, byte[] url);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_load_html(IntPtr v, byte[] html, byte[] base_url);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_resize(IntPtr v, int width, int height, float scale);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_width(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_height(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_loading(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr ye_view_url(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr ye_view_title(IntPtr v);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_serve_folder(IntPtr v, byte[] url_prefix, byte[] folder);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_set_resource_handler(IntPtr v, ResourceHandler handler, IntPtr user);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_resource_set(IntPtr res, byte[] data, int size, byte[] mime);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_mouse_move(IntPtr v, int x, int y);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_mouse_down(IntPtr v, int x, int y, int button);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_mouse_up(IntPtr v, int x, int y, int button);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_mouse_wheel(IntPtr v, int x, int y, float delta_y, float delta_x);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_mouse_leave(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_key_down(IntPtr v, int vk, byte[] key, int mods);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_key_up(IntPtr v, int vk, byte[] key, int mods);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_char(IntPtr v, uint ch);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_set_focus(IntPtr v, int focused);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_hit_test(IntPtr v, int x, int y);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_caret_rect(IntPtr v, int[] xywh);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_send(IntPtr v, byte[] type, byte[] data_json);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_eval(IntPtr v, byte[] script);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_trim_memory(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_respond(IntPtr v, ulong id, byte[] result_json);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_reject(IntPtr v, ulong id, byte[] message);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_set_navigation(IntPtr v, byte[] allowed_prefixes_json);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_choose_files_answer(IntPtr v, ulong id, byte[] paths_json);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_poll_event(IntPtr v, out ye_event e);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr ye_view_event_origin(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void ye_view_set_wake_handler(IntPtr v, WakeHandler handler, IntPtr user);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_update(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_idle_ms(IntPtr v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_render_bgra(IntPtr v, IntPtr bgra, int stride);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_render_bgra_changed(IntPtr v, IntPtr bgra, int stride, int[] rects, int max_rects);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int ye_view_render_d3d11(IntPtr v, IntPtr d3d11_texture);

        // NUL-terminated; null stays null
        public static byte[] Utf8(string s)
        {
            if (s == null) return null;

            int n = Encoding.UTF8.GetByteCount(s);
            byte[] b = new byte[n + 1];
            Encoding.UTF8.GetBytes(s, 0, s.Length, b, 0);
            return b;
        }

        public static string FromUtf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return string.Empty;

            int n = 0;
            while (Marshal.ReadByte(p, n) != 0) n++;
            if (n == 0) return string.Empty;

            byte[] b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return Encoding.UTF8.GetString(b);
        }
    }
}
