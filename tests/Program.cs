using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Yurba.Embed;

static class Program
{
    static int passed;
    static int total;

    static void Check(string name, bool ok, string detail = "")
    {
        total++;
        if (ok) passed++;

        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail.Length == 0 ? "" : " | " + detail));
    }

    sealed class Item
    {
        public string Name = "меч";
        public int Count { get; set; } = 2;
    }

    static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        Check("api version", NativeApi.ye_api_version() == NativeApi.ApiVersion);
        Check("json round trip", Json.Parse("{\"a\":[1,2.5,\"ж😀\",true,null],\"b\":{\"$bytes\":\"AQID\"}}").ToString() ==
                                 "{\"a\":[1,2.5,\"ж😀\",true,null],\"b\":{\"$bytes\":\"AQID\"}}");
        Check("json of .NET values", Json.Serialize(new Dictionary<string, object> { { "item", new Item() }, { "bytes", new byte[] { 1, 2, 3 } } }) ==
                                     "{\"item\":{\"Name\":\"меч\",\"Count\":2},\"bytes\":{\"$bytes\":\"AQID\"}}");
        Check("initialize", YurbaEmbed.Initialize(new Settings { Network = false }));

        var messages = new Dictionary<string, Json>();
        string title = null;
        string loaded = null;
        int mainThread = Thread.CurrentThread.ManagedThreadId;
        int handlerThread = -1;
        int handlerCalls = 0;
        int nativeThread = -1;

        var view = new View(320, 200, 1f, false);
        string messageOrigin = null;
        view.MessageReceived += (type, data) =>
        {
            messages[type] = data;
            messageOrigin = view.EventOrigin;
        };
        view.TitleChanged += t => title = t;
        view.Loaded += (url, error) => loaded = url + "|" + error;
        view.ConsoleMessage += (level, text) => Console.WriteLine("  console " + level + ": " + text);

        string requestOrigin = null;
        view.RequestReceived += r =>
        {
            requestOrigin = r.Origin;
            if (r.Type == "sum") r.Respond(r.Data[0].AsInt() + r.Data[1].AsInt());
            else r.Reject("unknown request " + r.Type);
        };

        view.Expose("math.add", a => a[0].AsNumber() + a[1].AsNumber());
        view.Expose("inventory.get", a => new[] { new Item() });
        view.Expose("echo.bytes", a =>
        {
            byte[] b = a[0].AsBytes();
            Array.Reverse(b);
            return b;
        });
        view.Expose("slow.upper", async a =>
        {
            await Task.Delay(50);
            nativeThread = Thread.CurrentThread.ManagedThreadId;
            return a[0].AsString().ToUpperInvariant();
        });
        view.Expose("fail", a => { throw new InvalidOperationException("нет денег"); });
        view.Expose("nothing", a => { });

        const string page = "<!doctype html><title>Привет</title><body style='margin:0; background: rgb(20, 140, 90)'>" +
                            "<input id=f style='position:absolute; left:0; top:0; width:200px; height:30px'>" +
                            "<script>" +
                            "yurba.send('hello', {text: 'привет 😀'});" +
                            "(async () => {" +
                            "  const data = await (await fetch('data.json')).json();" +
                            "  yurba.send('data', data);" +
                            "  yurba.send('sum', await yurba.request('sum', [2, 3]));" +
                            "  const n = yurba.native;" +
                            "  let failed = '';" +
                            "  try { await n.fail(); } catch (e) { failed = e.message; }" +
                            "  let missing = '';" +
                            "  try { await n.no.such(); } catch (e) { missing = e.message; }" +
                            "  const bytes = await n.echo.bytes(new Uint8Array([1, 2, 3]));" +
                            "  yurba.send('native', {add: await n.math.add(2, 3), items: await n.inventory.get()," +
                            "    upper: await n.slow.upper('привет'), failed, missing, nothing: typeof await n.nothing()," +
                            "    bytes: bytes instanceof Uint8Array ? Array.from(bytes) : String(bytes)});" +
                            "})();" +
                            "yurba.on('reply', (d) => yurba.send('reply-back', d));" +
                            "document.getElementById('f').addEventListener('input', e => yurba.send('typed', e.target.value));" +
                            "</script>";

        view.SetResourceHandler(url =>
        {
            Interlocked.Increment(ref handlerCalls);
            handlerThread = Thread.CurrentThread.ManagedThreadId;

            if (url == "https://ui.game/") return new Resource(Encoding.UTF8.GetBytes(page), "text/html");
            if (url == "https://ui.game/data.json") return new Resource(Encoding.UTF8.GetBytes("{\"ok\":true,\"word\":\"мир\"}"), "application/json");
            return null;
        });

        // the delegate must survive a collection while the DLL holds it
        GC.Collect();
        GC.WaitForPendingFinalizers();

        view.Load("https://ui.game/");

        bool Pump(Func<bool> done, int ms = 5000)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);

            while (DateTime.UtcNow < end)
            {
                view.Update();
                if (done()) return true;
                Thread.Sleep(5);
            }

            return false;
        }

        Json Got(string type) => messages.TryGetValue(type, out Json j) ? j : Json.Undefined;

        Pump(() => !Got("native").IsUndefined);

        Check("the title, UTF-8", view.Title == "Привет" && title == "Привет", view.Title);
        Check("the Loaded event", loaded == "https://ui.game/|", loaded ?? "none");
        Check("a message with non-ASCII text", Got("hello")["text"].AsString() == "привет 😀", Got("hello").ToString());
        Check("the resource handler on a worker thread", Got("data")["word"].AsString() == "мир" && handlerCalls >= 2 && handlerThread != mainThread,
              Got("data") + " calls " + handlerCalls);
        Check("a request answered", Got("sum").AsInt() == 5, Got("sum").ToString());
        Check("the origin of a message and a request", messageOrigin == "https://ui.game" && requestOrigin == "https://ui.game",
              messageOrigin + " " + requestOrigin);

        Json native = Got("native");
        Check("a C# function", native["add"].AsNumber() == 5, native.ToString());
        Check("a C# object as JSON", native["items"][0]["Name"].AsString() == "меч" && native["items"][0]["Count"].AsInt() == 2, native["items"].ToString());
        Check("an async C# function", native["upper"].AsString() == "ПРИВЕТ" && nativeThread != -1, native["upper"].ToString());
        Check("an exception rejects", native["failed"].AsString() == "нет денег", native["failed"].ToString());
        Check("an unknown function rejects", native["missing"].AsString().Contains("no.such"), native["missing"].ToString());
        Check("a void function gives undefined", native["nothing"].AsString() == "undefined", native["nothing"].ToString());
        Check("bytes both ways", native["bytes"].ToString() == "[3,2,1]", native["bytes"].ToString());

        view.Send("reply", new { score = 120, name = "ж" });
        Pump(() => !Got("reply-back").IsUndefined, 2000);
        Check("Send with a .NET object", Got("reply-back")["score"].AsInt() == 120 && Got("reply-back")["name"].AsString() == "ж", Got("reply-back").ToString());

        view.Eval("window.gone = new WeakRef({ big: new Array(1e6).fill(1.5) })");
        Pump(() => false, 50);
        view.TrimMemory();
        view.Eval("yurba.send('trimmed', gone.deref() === undefined)");
        Pump(() => !Got("trimmed").IsUndefined, 2000);
        Check("TrimMemory collects garbage", Got("trimmed").ToString() == "true", Got("trimmed").ToString());

        view.SetFocus(true);
        view.MouseDown(50, 15);
        view.MouseUp(50, 15);
        view.Text("ж😀");
        Pump(() => Got("typed").AsString() == "ж😀", 2000);
        Check("typing", Got("typed").AsString() == "ж😀", Got("typed").ToString());

        IntPtr buf = Marshal.AllocHGlobal(320 * 200 * 4);

        Pump(() => false, 200);
        bool drawn = view.RenderBgra(buf, 320 * 4);

        byte b = Marshal.ReadByte(buf, (150 * 320 + 200) * 4);
        byte g = Marshal.ReadByte(buf, (150 * 320 + 200) * 4 + 1);
        byte r = Marshal.ReadByte(buf, (150 * 320 + 200) * 4 + 2);
        Check("render into memory", drawn && r == 20 && g == 140 && b == 90, r + " " + g + " " + b);

        var rects = new int[4 * 4];
        int none = view.RenderBgraChanged(buf, 320 * 4, rects);
        Check("nothing changed since", none == 0, none.ToString());
        Marshal.FreeHGlobal(buf);

        view.Dispose();
        bool threw = false;
        try
        {
            view.Update();
        }
        catch (ObjectDisposedException)
        {
            threw = true;
        }

        Check("a disposed view throws", threw);

        YurbaEmbed.Shutdown();
        Console.WriteLine("passed " + passed + " of " + total);
        return passed == total ? 0 : 1;
    }
}
