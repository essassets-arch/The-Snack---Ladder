#if UNITY_ANDROID
using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEngine;

namespace SnackAndLadder.Editor
{
    /// <summary>
    /// Eliminates Unity 6.6's default 926-byte Unity-cube fallback in launcher/src/main/res/mipmap-mdpi/app_icon.png
    /// by writing crisp Snack &amp; Ladder legacy/fallback app_icon.png assets across all 6 Android densities
    /// (ldpi..xxxhdpi) alongside the Adaptive Icon layers generated from PlayerSettings.
    /// Runs strictly on CPU via Texture2D.GetPixelBilinear so it works reliably in -batchmode -nographics builds.
    /// </summary>
    public sealed class SnackAndroidIconPostProcessor : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 100;

        private static readonly (string Folder, int Size)[] Densities =
        {
            ("mipmap-ldpi", 36),
            ("mipmap-mdpi", 48),
            ("mipmap-hdpi", 72),
            ("mipmap-xhdpi", 96),
            ("mipmap-xxhdpi", 144),
            ("mipmap-xxxhdpi", 192)
        };

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            DirectoryInfo parent = Directory.GetParent(unityLibraryPath);
            if (parent == null) return;

            string launcherResDir = Path.Combine(parent.FullName, "launcher", "src", "main", "res");
            if (!Directory.Exists(launcherResDir))
            {
                Debug.LogWarning($"[SnackAndroidIconPostProcessor] Launcher res dir not found at {launcherResDir}");
                return;
            }

            Texture2D squareIcon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/AppIcon_512.png");
            Texture2D roundIcon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/AppIcon_Round_512.png") ?? squareIcon;

            if (squareIcon == null || !squareIcon.isReadable)
            {
                Debug.LogWarning("[SnackAndroidIconPostProcessor] AppIcon_512.png is missing or not readable; skipping legacy mipmap override.");
                return;
            }

            int written = 0;
            foreach (var (folder, size) in Densities)
            {
                string targetDir = Path.Combine(launcherResDir, folder);
                Directory.CreateDirectory(targetDir);

                WriteResizedPng(squareIcon, size, Path.Combine(targetDir, "app_icon.png"));
                written++;

                // If Unity or an Android template emitted app_icon_round.png, overwrite it cleanly too
                string roundPath = Path.Combine(targetDir, "app_icon_round.png");
                if (File.Exists(roundPath) && roundIcon != null && roundIcon.isReadable)
                {
                    WriteResizedPng(roundIcon, size, roundPath);
                    written++;
                }
            }

            Debug.Log($"[SnackAndroidIconPostProcessor] Replaced Android app_icon.png across all 6 densities ({written} PNGs written into {launcherResDir}).");
        }

        private static void WriteResizedPng(Texture2D source, int size, string outputPath)
        {
            var dst = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
            try
            {
                Color[] pixels = new Color[size * size];
                float inv = 1f / size;
                for (int y = 0; y < size; y++)
                {
                    float v = (y + 0.5f) * inv;
                    int row = y * size;
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) * inv;
                        pixels[row + x] = source.GetPixelBilinear(u, v);
                    }
                }
                dst.SetPixels(pixels);
                dst.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                byte[] pngBytes = dst.EncodeToPNG();
                File.WriteAllBytes(outputPath, pngBytes);
            }
            finally
            {
                Object.DestroyImmediate(dst);
            }
        }
    }
}
#endif
