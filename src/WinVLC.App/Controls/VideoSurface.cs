using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Controls;
using WinRT;

namespace WinVLC.Controls;

/// <summary>
/// The area VLC's engine draws video into. It creates a graphics device and a swap chain, shows the
/// swap chain in the window, and hands both to the engine as startup options.
/// Calls Direct3D through function pointers so it works in a native build.
/// </summary>
public sealed unsafe partial class VideoSurface : SwapChainPanel
{
    // The engine reads the size to render at from these two values on the swap chain.
    private static readonly Guid WidthKey = new(0xf1b59347, 0x1643, 0x411a, 0xad, 0x6b, 0xc7, 0x80, 0x17, 0x7a, 0x06, 0xb6);
    private static readonly Guid HeightKey = new(0x6ea976a0, 0x9d60, 0x4bb7, 0xa5, 0xa9, 0x7d, 0xd1, 0x18, 0x7f, 0xc9, 0xbd);
    private static readonly Guid Factory2Id = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
    private static readonly Guid Device1Id = new("77db970f-6276-48ba-ba28-070143b4392c");
    private static readonly Guid SwapChain2Id = new("a8be2ac4-199f-4946-b331-79599fb98de7");
    private static readonly Guid PanelNativeId = new("63aad0b8-7c24-40ff-85a8-640d944cc325");

    // These live as long as the window: the engine keeps using them until it is shut down.
    private void* _device, _context, _swapChain, _swapChain2;

    /// <summary>Raised once, when the engine can be started with the given options.</summary>
    public event Action<string[]>? Ready;

    public VideoSurface()
    {
        SizeChanged += (_, _) => { if (_swapChain != null) UpdateSize(); else Create(); };
        CompositionScaleChanged += (_, _) => { if (_swapChain != null) { UpdateScale(); UpdateSize(); } };
    }

    private int PixelWidth => (int)(ActualWidth * CompositionScaleX);
    private int PixelHeight => (int)(ActualHeight * CompositionScaleY);

    private void Create()
    {
        if (PixelWidth <= 0 || PixelHeight <= 0) return;
        const uint bgra = 0x20, video = 0x800;
        const int hardware = 1, warp = 5;
        void* device, context;
        // Graphics hardware with video support, then without it, then Windows' software renderer.
        if (D3D11CreateDevice(null, hardware, 0, bgra | video, null, 0, 7, &device, null, &context) < 0
            && D3D11CreateDevice(null, hardware, 0, bgra, null, 0, 7, &device, null, &context) < 0)
            Check(D3D11CreateDevice(null, warp, 0, bgra, null, 0, 7, &device, null, &context));
        _device = device;
        _context = context;

        void* factory;
        fixed (Guid* id = &Factory2Id) Check(CreateDXGIFactory2(0, id, &factory));
        var shape = new SwapChainShape { Width = (uint)PixelWidth, Height = (uint)PixelHeight, Format = 87, SampleCount = 1, Usage = 0x20, BufferCount = 2, SwapEffect = 3 };
        void* chain;
        Check(((delegate* unmanaged<void*, void*, SwapChainShape*, void*, void**, int>)Method(factory, 24))(factory, _device, &shape, null, &chain));
        Marshal.Release((nint)factory);
        _swapChain = chain;

        var dxgi = Query(_device, Device1Id);
        Check(((delegate* unmanaged<void*, uint, int>)Method(dxgi, 12))(dxgi, 1)); // never queue more than one frame
        Marshal.Release((nint)dxgi);

        var panel = Query((void*)((IWinRTObject)this).NativeObject.ThisPtr, PanelNativeId);
        Check(((delegate* unmanaged<void*, void*, int>)Method(panel, 3))(panel, _swapChain));
        Marshal.Release((nint)panel);

        _swapChain2 = Query(_swapChain, SwapChain2Id);
        UpdateScale();
        UpdateSize();
        Ready?.Invoke([$"--winrt-d3dcontext=0x{(nint)_context:x}", $"--winrt-swapchain=0x{(nint)_swapChain:x}"]);
    }

    private void UpdateSize()
    {
        Put(WidthKey, PixelWidth);
        Put(HeightKey, PixelHeight);
        void Put(Guid key, int value) => ((delegate* unmanaged<void*, Guid*, uint, void*, int>)Method(_swapChain, 3))(_swapChain, &key, sizeof(int), &value);
    }

    /// <summary>The picture is drawn in real pixels, so it is scaled back down to the window's units.</summary>
    private void UpdateScale()
    {
        var matrix = stackalloc float[6] { 1 / CompositionScaleX, 0, 0, 1 / CompositionScaleY, 0, 0 };
        ((delegate* unmanaged<void*, float*, int>)Method(_swapChain2, 34))(_swapChain2, matrix);
    }

    private static void* Method(void* instance, int index) => (*(void***)instance)[index];
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    private static void* Query(void* instance, Guid id)
    {
        void* result;
        Check(((delegate* unmanaged<void*, Guid*, void**, int>)Method(instance, 0))(instance, &id, &result));
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SwapChainShape { public uint Width, Height, Format; public int Stereo; public uint SampleCount, SampleQuality, Usage, BufferCount, Scaling, SwapEffect, AlphaMode, Flags; }

    [LibraryImport("d3d11.dll")]
    private static partial int D3D11CreateDevice(void* adapter, int driverType, nint software, uint flags, void* levels, uint levelCount, uint sdkVersion, void** device, void* level, void** context);
    [LibraryImport("dxgi.dll")]
    private static partial int CreateDXGIFactory2(uint flags, Guid* id, void** factory);
}
