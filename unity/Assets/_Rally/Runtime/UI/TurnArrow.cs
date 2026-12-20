using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.UI
{
    /// <summary>
    /// The pace note as an arrow (owner 2026-12-20: "should just show an arrow (hard left(-120 degrees), left(-90), soft left(-45) and
    /// straight(0 degrees) and similarly to the right with a display of meters straight under arrow"): a stem up from the bottom that
    /// bends by <see cref="Angle"/> degrees at the centre (negative left, 0 straight on), with a head at its end. Drawn with Painter2D in
    /// the element's text colour.
    /// </summary>
    public sealed class TurnArrow : VisualElement
    {
        float angle;

        public TurnArrow() { AddToClassList("turnArrow"); pickingMode = PickingMode.Ignore; generateVisualContent += Draw; }

        /// <summary>Degrees: −120, −90, −45, 0, 45, 90, 120 (negative left).</summary>
        public float Angle { get => angle; set { if (angle == value) return; angle = value; MarkDirtyRepaint(); } }

        /// <summary>The note's arrow angle for a turn: easy 45°, medium 90°, hairpin 120°; left negative.</summary>
        public static float For(int severity, bool left) => (severity <= 0 ? 45f : severity == 1 ? 90f : 120f) * (left ? -1f : 1f);

        void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            float s = Mathf.Min(r.width, r.height);
            if (s <= 0f) return;
            var c = new Vector2(r.center.x, r.center.y + s * 0.12f);
            float len = s * 0.36f, w = s * 0.11f;
            float a = angle * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
            var tip = c + dir * len;
            var p = mgc.painter2D;
            p.strokeColor = resolvedStyle.color;
            p.fillColor = resolvedStyle.color;
            p.lineWidth = w;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Butt;
            p.BeginPath();
            p.MoveTo(new Vector2(c.x, r.yMax - s * 0.04f));
            p.LineTo(c);
            p.LineTo(tip - dir * (w * 1.2f));
            p.Stroke();
            var side = new Vector2(-dir.y, dir.x);
            float head = s * 0.2f;
            p.BeginPath();
            p.MoveTo(tip + dir * (head * 0.35f));
            p.LineTo(tip - dir * head * 0.75f + side * head * 0.75f);
            p.LineTo(tip - dir * head * 0.75f - side * head * 0.75f);
            p.ClosePath();
            p.Fill();
        }
    }
}
