using System.Collections;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Rally.Tests.Play
{
    /// <summary>
    /// The origin jumps every 2,048 m (FloatingOrigin). In the frame it does, the ground's table of tiles must already be told in the new coordinates when the camera draws: told a frame later, the
    /// ground by the road was gone and the road ahead stood on end for that frame (12 km through Oslo, 2026-12-28).
    /// </summary>
    public class OriginJumpTests
    {
        /// <summary>After every Update of the frame and before it is drawn (in batch mode no camera draws).</summary>
        sealed class Late : MonoBehaviour { public System.Action Do; void LateUpdate() => Do?.Invoke(); }

        [UnityTest]
        public IEnumerator TheGroundIsLookedUpInTheOriginsCoordinates_InEveryFrameDrawn()
        {
            SceneManager.LoadScene("Assets/_Rally/Scenes/Rally.unity");
            yield return null;
            var game = Object.FindAnyObjectByType<GameController>();
            float until = Time.realtimeSinceStartup + 20f;
            while (game.Phase != Phase.Intro && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(Phase.Intro, game.Phase, "the world did not load");
            var car = Object.FindAnyObjectByType<CarController>();
            int drawn = 0, jumps = 0; string wrong = null;
            void Draw()
            {
                drawn++; Vector4 w = Shader.GetGlobalVector("_CoarseWindow"); var o = FloatingOrigin.Origin;
                double e = (w.x + o.E) / w.z, n = (w.y + o.N) / w.z;   // the window's corner is a tile's corner
                double off = System.Math.Max(System.Math.Abs(e - System.Math.Round(e)), System.Math.Abs(n - System.Math.Round(n))) * w.z;
                if (off > 1) wrong ??= $"drawn after jump {jumps} with the ground {off:0} m off its tiles";
            }
            void Jump(Unity.Mathematics.double2 _) => jumps++;
            var late = new GameObject("Late").AddComponent<Late>(); late.Do = Draw; FloatingOrigin.Rebased += Jump;
            try
            {
                for (int k = 0; k < 3; k++)
                {
                    car.State.Pos.x += 2300; car.State.VisualPos.x += 2300;   // past RebaseDistance, and no whole number of tiles
                    for (int f = 0; f < 5; f++) yield return null;
                }
            }
            finally { Object.Destroy(late.gameObject); FloatingOrigin.Rebased -= Jump; }
            Assert.GreaterOrEqual(jumps, 3, "the origin moved"); Assert.Greater(drawn, 5, "frames drawn"); Assert.IsNull(wrong, wrong);
        }
    }
}
