using System.ComponentModel;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace BtldMapEditor;

/// <summary>Double-buffered OpenGL surface for the existing map HWND. All calls are on the UI thread.</summary>
internal sealed class Win32MapSurface : IDisposable
{
    private readonly IntPtr window;
    private IntPtr dc, gl;
    private GRGlInterface api;
    private GRBackendRenderTarget target;
    private SKSurface surface;
    private Size size;
    private int stencil;
    public GRContext Context { get; private set; }

    public Win32MapSurface(IntPtr window)
    {
        this.window = window;
        try
        {
            dc = GetDC(window);
            if (dc == IntPtr.Zero) throw new Win32Exception();
            var format = new PixelFormatDescriptor { Size = (ushort)Marshal.SizeOf<PixelFormatDescriptor>(), Version = 1,
                Flags = 0x04 | 0x20 | 0x01, ColorBits = 32, AlphaBits = 8, StencilBits = 8 };
            if (GetPixelFormat(dc) == 0)
            {
                int chosen = ChoosePixelFormat(dc, ref format);
                if (chosen == 0 || !SetPixelFormat(dc, chosen, ref format)) throw new Win32Exception();
            }
            gl = wglCreateContext(dc);
            if (gl == IntPtr.Zero) throw new Win32Exception();
            MakeCurrent();
            glGetIntegerv(0x0D57, out stencil); // GL_STENCIL_BITS
            api = GRGlInterface.Create() ?? throw new InvalidOperationException("OpenGL driver unavailable.");
            Context = GRContext.CreateGl(api) ?? throw new InvalidOperationException("Skia could not initialize OpenGL.");
        }
        catch { Dispose(); throw; }
    }

    public void MakeCurrent()
    {
        if (!wglMakeCurrent(dc, gl)) throw new Win32Exception();
    }

    public bool ActivateForRelease()
    {
        if (wglMakeCurrent(dc, gl)) return true;
        Context?.AbandonContext();
        return false;
    }

    public SKCanvas BeginFrame(Size requested)
    {
        MakeCurrent();
        if (surface != null && size == requested) return surface.Canvas;
        surface?.Dispose();
        surface = null;
        target?.Dispose();
        target = new GRBackendRenderTarget(requested.Width, requested.Height, 0, stencil, new GRGlFramebufferInfo(0, 0x8058));
        surface = SKSurface.Create(Context, target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888)
            ?? throw new InvalidOperationException("Could not wrap the window framebuffer.");
        size = requested;
        return surface.Canvas;
    }

    public void Present()
    {
        Context.Flush(true, false);
        if (!SwapBuffers(dc)) throw new Win32Exception();
    }

    public void Dispose()
    {
        if (gl != IntPtr.Zero)
        {
            bool current = ActivateForRelease();
            surface?.Dispose();
            target?.Dispose();
            Context?.Dispose();
            api?.Dispose();
            if (current) wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            wglDeleteContext(gl);
            gl = IntPtr.Zero;
        }
        if (dc != IntPtr.Zero) { ReleaseDC(window, dc); dc = IntPtr.Zero; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelFormatDescriptor
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift,
            AlphaBits, AlphaShift, AccumBits, AccumRed, AccumGreen, AccumBlue, AccumAlpha, DepthBits,
            StencilBits, AuxBuffers, LayerType, Reserved;
        public uint LayerMask, VisibleMask, DamageMask;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormatDescriptor format);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool SetPixelFormat(IntPtr dc, int number, ref PixelFormatDescriptor format);
    [DllImport("gdi32.dll")] private static extern int GetPixelFormat(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool SwapBuffers(IntPtr dc);
    [DllImport("opengl32.dll", SetLastError = true)] private static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport("opengl32.dll", SetLastError = true)] private static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);
    [DllImport("opengl32.dll")] private static extern bool wglDeleteContext(IntPtr context);
    [DllImport("opengl32.dll")] private static extern void glGetIntegerv(uint name, out int value);
}
