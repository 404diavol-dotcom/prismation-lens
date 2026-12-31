using System;
using System.Drawing;

// What was on the screen at the moment of the hotkey.
class CapturedFrame : IDisposable
{
    public readonly Bitmap Picture;

    // The same frame in full brightness, or null on an ordinary display.
    public readonly HdrPicture Hdr;

    // The screen was changing at that moment, so it should be changing after the return too.
    public bool IsMoving;

    public CapturedFrame(Bitmap picture, HdrPicture hdr = null)
    {
        Picture = picture;
        Hdr = hdr;
    }

    public void Dispose()
    {
        Picture.Dispose();
    }
}
