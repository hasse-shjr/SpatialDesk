using System;
using System.IO;
using System.Runtime.InteropServices;

// ImageIO and CoreGraphics are supplied by macOS. No Unity API runs on the decoder thread.
internal static class MacJpeg
{
    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    const string IO = "/System/Library/Frameworks/ImageIO.framework/ImageIO";
    [DllImport(CF)] static extern IntPtr CFDataCreate(IntPtr allocator, byte[] bytes, long length);
    [DllImport(CF)] static extern void CFRelease(IntPtr value);
    [DllImport(IO)] static extern IntPtr CGImageSourceCreateWithData(IntPtr data, IntPtr options);
    [DllImport(IO)] static extern IntPtr CGImageSourceCreateImageAtIndex(IntPtr source, ulong index, IntPtr options);
    [DllImport(CG)] static extern ulong CGImageGetWidth(IntPtr image);
    [DllImport(CG)] static extern ulong CGImageGetHeight(IntPtr image);
    [DllImport(CG)] static extern IntPtr CGColorSpaceCreateDeviceRGB();
    [DllImport(CG)] static extern IntPtr CGBitmapContextCreate(IntPtr data, ulong w, ulong h, ulong bits, ulong stride, IntPtr space, uint flags);
    [DllImport(CG)] static extern void CGContextTranslateCTM(IntPtr context, double x, double y);
    [DllImport(CG)] static extern void CGContextScaleCTM(IntPtr context, double x, double y);
    [DllImport(CG)] static extern void CGContextDrawImage(IntPtr context, Rect rect, IntPtr image);

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public double x, y, width, height; }

    internal sealed class Frame
    {
        public readonly int Width, Height;
        public readonly byte[] Pixels;
        public ulong CaptureNS;
        public Frame(int width, int height)
        {
            Width = width;
            Height = height;
            Pixels = new byte[width * height * 4];
        }
    }

    // Optional APP15 immediately after SOI. Legacy JPEGs have no capture stamp.
    internal static ulong CaptureTimestamp(byte[] jpeg, int size)
    {
        if (jpeg == null || size > jpeg.Length || size < 18 || jpeg[0] != 255 || jpeg[1] != 216 || jpeg[2] != 255 ||
            jpeg[3] != 239 || jpeg[4] != 0 || jpeg[5] != 14 || jpeg[6] != 83 ||
            jpeg[7] != 68 || jpeg[8] != 48 || jpeg[9] != 49) return 0;
        ulong value = 0;
        for (int i = 10; i < 18; i++) value = (value << 8) | jpeg[i];
        return value;
    }

    public static Frame Decode(byte[] jpeg, int size, Frame reusable)
    {
        if (jpeg == null || size < 2 || size > jpeg.Length) throw new InvalidDataException("Invalid buffer size");
        IntPtr data = IntPtr.Zero, source = IntPtr.Zero, image = IntPtr.Zero;
        IntPtr space = IntPtr.Zero, context = IntPtr.Zero;
        GCHandle pinned = default;
        try
        {
            data = CFDataCreate(IntPtr.Zero, jpeg, size);
            if (data != IntPtr.Zero) source = CGImageSourceCreateWithData(data, IntPtr.Zero);
            if (source != IntPtr.Zero) image = CGImageSourceCreateImageAtIndex(source, 0, IntPtr.Zero);
            if (image == IntPtr.Zero) throw new InvalidDataException("Invalid JPEG image");
            ulong w = CGImageGetWidth(image), h = CGImageGetHeight(image);
            if (w == 0 || w > 1280 || h == 0 || h > 720) throw new InvalidDataException("Invalid capture dimensions");
            var frame = reusable != null && reusable.Width == (int)w && reusable.Height == (int)h
                ? reusable : new Frame((int)w, (int)h);
            pinned = GCHandle.Alloc(frame.Pixels, GCHandleType.Pinned);
            space = CGColorSpaceCreateDeviceRGB();
            // 32-bit big-endian component order, premultiplied last: R,G,B,A.
            context = CGBitmapContextCreate(pinned.AddrOfPinnedObject(), w, h, 8, w * 4, space, 0x4001);
            if (context == IntPtr.Zero) throw new InvalidDataException("Cannot allocate JPEG decoder context");
            CGContextTranslateCTM(context, 0, h);
            CGContextScaleCTM(context, 1, -1);
            CGContextDrawImage(context, new Rect { width = w, height = h }, image);
            frame.CaptureNS = CaptureTimestamp(jpeg, size);
            return frame;
        }
        finally
        {
            if (context != IntPtr.Zero) CFRelease(context);
            if (space != IntPtr.Zero) CFRelease(space);
            if (pinned.IsAllocated) pinned.Free();
            if (image != IntPtr.Zero) CFRelease(image);
            if (source != IntPtr.Zero) CFRelease(source);
            if (data != IntPtr.Zero) CFRelease(data);
        }
    }
}
