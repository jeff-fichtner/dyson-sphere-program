using System.Collections;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    public static class ViewTools
    {
        [LiveTool("screenshot", "A picture of what the player sees, with the game's windows, or of the world alone.")]
        public static IEnumerator Screenshot(
            [Arg("The world alone, without the game's windows")] bool worldOnly = false,
            [Arg("Its width in pixels")] int width = 1280)
        {
            yield return new WaitForEndOfFrame();
            var full = worldOnly ? World(width) : ScreenCapture.CaptureScreenshotAsTexture();
            var picture = full.width > width ? Shrink(full, width) : full;
            var size = new { picture.width, picture.height };
            var bytes = picture.EncodeToJPG(85);
            Object.Destroy(full);
            Object.Destroy(picture);
            yield return new Answer(size, bytes, "image/jpeg");
        }

        private static Texture2D World(int width)
        {
            var camera = GameCamera.main != null ? GameCamera.main : throw new ToolException("The game has no camera now");
            var target = RenderTexture.GetTemporary(width, Mathf.RoundToInt(width / camera.aspect), 24);
            var before = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = before;
            return Read(target);
        }

        private static Texture2D Shrink(Texture2D from, int width)
        {
            var target = RenderTexture.GetTemporary(width, Mathf.RoundToInt((float)from.height * width / from.width));
            Graphics.Blit(from, target);
            return Read(target);
        }

        private static Texture2D Read(RenderTexture from)
        {
            var before = RenderTexture.active;
            RenderTexture.active = from;
            var picture = new Texture2D(from.width, from.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
            picture.Apply();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(from);
            return picture;
        }
    }
}
