using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

static class Jpeg
{
    public static void Save(Bitmap picture, Stream stream, long quality)
    {
        ImageCodecInfo encoder = ImageCodecInfo.GetImageEncoders().First(x => x.FormatID == ImageFormat.Jpeg.Guid);
        using (var options = new EncoderParameters(1))
        {
            options.Param[0] = new EncoderParameter(Encoder.Quality, quality);
            picture.Save(stream, encoder, options);
        }
    }
}
