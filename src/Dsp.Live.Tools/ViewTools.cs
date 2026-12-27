using System.Collections;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    public static class ViewTools
    {
        [LiveTool("screenshot", "A picture of what the player sees, with the game's windows, or of the world alone, or of a place on the planet the player is on, seen from the air.")]
        public static IEnumerator Screenshot(
            [Arg("The world alone, without the game's windows")] bool worldOnly = false,
            [Arg("Its width in pixels")] int width = 1280,
            [Arg("Look at this latitude instead of the player's view")] double? latitude = null,
            [Arg("Look at this longitude")] double? longitude = null,
            [Arg("From this many metres away")] float distance = 60,
            [Arg("How far down the camera looks, in degrees: 90 is straight down")] float tilt = 45,
            [Arg("The way the camera looks, in degrees from north")] float heading = 0)
        {
            yield return new WaitForEndOfFrame();
            Pose? from = null;
            if (latitude != null && longitude != null)
            {
                var place = Here.Ground(Here.Planet(0), latitude.Value, longitude.Value);
                var facing = Maths.SphericalRotation(place, heading) * Quaternion.Euler(tilt, 0, 0);
                from = new Pose(place - (facing * Vector3.forward * distance), facing);
            }
            var full = worldOnly || from != null ? World(width, from) : ScreenCapture.CaptureScreenshotAsTexture();
            var picture = full.width > width ? Shrink(full, width) : full;
            var size = new { picture.width, picture.height };
            var bytes = picture.EncodeToJPG(85);
            Object.Destroy(full);
            Object.Destroy(picture);
            yield return new Answer(size, bytes, "image/jpeg");
        }

        private static Texture2D World(int width, Pose? from)
        {
            var camera = GameCamera.main != null ? GameCamera.main : throw new ToolException("The game has no camera now");
            var target = RenderTexture.GetTemporary(width, Mathf.RoundToInt(width / camera.aspect), 24);
            var before = camera.targetTexture;
            var view = new Pose(camera.transform.position, camera.transform.rotation);
            try
            {
                if (from != null)
                {
                    camera.transform.SetPositionAndRotation(from.Value.position, from.Value.rotation);
                    // What is drawn was worked out for the player's view; the game's own screenshots do this again too.
                    if (GameMain.localPlanet?.factoryLoaded == true)
                    {
                        GameMain.localPlanet.factoryModel.DrawInstancedBatches(camera, forceRender: true);
                    }
                    GameMain.data.spaceSector?.model.DrawInstancedBatches(camera, forceRender: true);
                }
                camera.targetTexture = target;
                camera.Render();
            }
            finally
            {
                camera.targetTexture = before;
                camera.transform.SetPositionAndRotation(view.position, view.rotation);
            }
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
