using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

// Hem HEIC_Donustur.exe hem de Windows klasorleri icin KucukResim.dll icine derlenir.
namespace HeicDonustur
{
    internal sealed class HeicPicture
    {
        public Bitmap Image;
        public int Width;
        public int Height;
        public string Date;
    }

    internal static class HeicReader
    {
        public static HeicPicture Read(byte[] data, int maxWidth, int maxHeight)
        {
            using (ImageMagick.MagickImage img = new ImageMagick.MagickImage(data))
            {
                img.AutoOrient();
                HeicPicture result = new HeicPicture();
                result.Width = (int)img.Width;
                result.Height = (int)img.Height;

                ImageMagick.IExifProfile exif = img.GetExifProfile();
                if (exif != null)
                {
                    ImageMagick.IExifValue<string> v = exif.GetValue(ImageMagick.ExifTag.DateTimeOriginal);
                    DateTime d;
                    if (v != null && DateTime.TryParseExact((v.Value ?? "").Trim('\0', ' '), "yyyy:MM:dd HH:mm:ss",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                    {
                        result.Date = d.ToString("d MMMM yyyy HH:mm", CultureInfo.GetCultureInfo("tr-TR"));
                    }
                }

                double ratio = Math.Min(1.0, Math.Min(maxWidth / (double)img.Width, maxHeight / (double)img.Height));
                if (ratio < 1.0)
                {
                    img.Scale((uint)Math.Max(1, Math.Round(img.Width * ratio)), (uint)Math.Max(1, Math.Round(img.Height * ratio)));
                }
                img.TransformColorSpace(ImageMagick.ColorProfiles.SRGB);

                int w = (int)img.Width, h = (int)img.Height;
                // Ham BGRA baytlari. (GetPixels kullanilmaz: Windows'un C# 5 derleyicisi o turu desteklemiyor.)
                img.Depth = 8;
                byte[] px = img.ToByteArray(ImageMagick.MagickFormat.Bgra);
                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    for (int y = 0; y < h; y++)
                    {
                        Marshal.Copy(px, y * w * 4, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w * 4);
                    }
                }
                finally { bmp.UnlockBits(bd); }
                result.Image = bmp;
                return result;
            }
        }
    }
}
