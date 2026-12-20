using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace ZSE.Launcher
{
    /// <summary>
    /// Canonical ZSE civil-defense color palette and embedded branding asset loader.
    /// </summary>
    internal static class ZsePalette
    {
        public static readonly Color Canvas = Color.FromArgb(14, 20, 26);           // #0E141A
        public static readonly Color Surface = Color.FromArgb(22, 30, 38);          // #161E26
        public static readonly Color SurfaceElevated = Color.FromArgb(30, 39, 49);  // #1E2731
        public static readonly Color SurfaceInput = Color.FromArgb(12, 17, 23);     // #0C1117
        public static readonly Color Border = Color.FromArgb(45, 50, 56);           // #2D3238
        public static readonly Color BorderStrong = Color.FromArgb(68, 76, 84);

        public static readonly Color Amber = Color.FromArgb(217, 164, 38);          // #D9A426
        public static readonly Color AmberHover = Color.FromArgb(233, 185, 60);     // #E9B93C
        public static readonly Color AmberPress = Color.FromArgb(182, 134, 24);
        public static readonly Color AmberWash = Color.FromArgb(46, 38, 22);

        public static readonly Color Red = Color.FromArgb(199, 56, 43);             // #C7382B
        public static readonly Color RedHover = Color.FromArgb(221, 74, 60);        // #DD4A3C
        public static readonly Color RedPress = Color.FromArgb(162, 42, 32);
        public static readonly Color RedWash = Color.FromArgb(34, 21, 22);

        public static readonly Color Moss = Color.FromArgb(110, 161, 107);          // #6EA16B
        public static readonly Color MossWash = Color.FromArgb(22, 34, 26);

        public static readonly Color TextPrimary = Color.FromArgb(236, 238, 235);   // #ECEEEB
        public static readonly Color TextSecondary = Color.FromArgb(180, 184, 177); // #B4B8B1
        public static readonly Color TextMuted = Color.FromArgb(127, 133, 128);     // #7F8580
        public static readonly Color TextOnAmber = Color.FromArgb(20, 27, 34);      // #141B22

        private const string KeyArtResourceName = "ZSE.Launcher.Assets.KeyArt.png";
        private const string TitleLogoResourceName = "ZSE.Launcher.Assets.TitleLogo.png";
        private const string AppIconResourceName = "ZSE.Launcher.Assets.AppIcon.ico";

        public static Bitmap? LoadKeyArt() => LoadEmbeddedBitmap(KeyArtResourceName);
        public static Bitmap? LoadTitleLogo() => LoadEmbeddedBitmap(TitleLogoResourceName);

        public static Icon? LoadAppIcon()
        {
            try
            {
                using Stream? stream = typeof(ZsePalette).Assembly.GetManifestResourceStream(AppIconResourceName);
                if (stream == null)
                {
                    return null;
                }

                return new Icon(stream);
            }
            catch
            {
                return null;
            }
        }

        public static string? ExtractEmbeddedIconTo(string destinationPath)
        {
            try
            {
                using Stream? stream = typeof(ZsePalette).Assembly.GetManifestResourceStream(AppIconResourceName);
                if (stream == null)
                {
                    return null;
                }

                string? dir = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                using var fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
                stream.CopyTo(fs);
                return destinationPath;
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap? LoadEmbeddedBitmap(string resourceName)
        {
            try
            {
                Assembly asm = typeof(ZsePalette).Assembly;
                using Stream? stream = asm.GetManifestResourceStream(resourceName);
                if (stream == null)
                {
                    return null;
                }

                // Clone into an independent Bitmap so the stream can be disposed cleanly.
                using var temp = Image.FromStream(stream);
                return new Bitmap(temp);
            }
            catch
            {
                return null;
            }
        }
    }
}
