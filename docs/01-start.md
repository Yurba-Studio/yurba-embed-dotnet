# Getting started

## A whole program

A console program that serves a folder as `https://ui.game/`, gives the page a C# function, waits for the page's
`ready` message and renders it into memory.

```csharp
using System;
using System.Runtime.InteropServices;
using Yurba.Embed;

class Program
{
    static void Main()
    {
        if (!YurbaEmbed.Initialize(new Settings { Network = false }))
            throw new Exception("yurba-embed.dll is missing, of another version, or the engine couldn't start");

        var view = new View(1280, 720, scale: 1f, transparent: true);
        view.ServeFolder("https://ui.game/", @"C:\Game\ui");       // the page sees an ordinary https site
        view.Expose("player.name", args => "Ada");                 // await yurba.native.player.name()

        bool ready = false;
        view.MessageReceived += (type, data) => { if (type == "ready") ready = true; };   // yurba.send('ready')
        view.Loaded += (url, error) => { if (error != "") Console.WriteLine("failed: " + error); };
        view.Load("https://ui.game/index.html");

        IntPtr pixels = Marshal.AllocHGlobal(1280 * 720 * 4);
        while (!ready)                     // every frame, on the thread that created the view
        {
            if (view.Update())             // runs the page and raises events; true: the picture changed
                view.RenderBgra(pixels, 1280 * 4);   // premultiplied BGRA
            System.Threading.Thread.Sleep(Math.Max(1, Math.Min(view.IdleMs, 16)));
        }
        Marshal.FreeHGlobal(pixels);
        Console.WriteLine(view.Title);
        view.Dispose();                    // before Shutdown
        YurbaEmbed.Shutdown();
    }
}
```

`C:\Game\ui\index.html`:

```html
<title>Menu</title>
<p id="name"></p>
<script>
  yurba.native.player.name().then(n => { document.getElementById('name').textContent = n; yurba.send('ready'); });
</script>
```

## The main pieces

- `YurbaEmbed.Initialize(settings)` starts the engine once; `YurbaEmbed.Shutdown()` after every view is disposed.
- `new View(width, height)` makes a view; `ServeFolder` and `SetResourceHandler` give it the program's files.
- `View.Expose(name, fn)` is a C# function the page calls as `await yurba.native.<name>()`; `View.Send` and the
  events (`MessageReceived`, `RequestReceived`, `Loaded`...) carry messages both ways.
- `View.Update()` runs the page and raises its events; `RenderBgra` and `RenderD3D11` draw the picture.

Next: [Building](02-building.md), then the [API](03-api.md).
