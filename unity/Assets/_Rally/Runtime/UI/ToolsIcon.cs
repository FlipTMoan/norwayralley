using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.UI
{
    /// <summary>
    /// The roadside-repair icon (owner 2026-12-10: "show an icon with tools, not just a button"): an open-end wrench crossed
    /// with a screwdriver, drawn as vectors with UI Toolkit's Painter2D in a 24 × 24 view box scaled to the element, so it is
    /// sharp at any size and DPR. Drawn in the element's text colour (dark on the amber buttons, amber on the HUD).
    /// </summary>
    public sealed class ToolsIcon : VisualElement
    {
        public ToolsIcon()
        {
            AddToClassList("toolsIcon");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            float k = Mathf.Min(r.width, r.height) / 24f;
            if (k <= 0f) return;
            var o = new Vector2(r.x + (r.width - 24f * k) * 0.5f, r.y + (r.height - 24f * k) * 0.5f);
            Vector2 P(float x, float y) => o + new Vector2(x, y) * k;
            var p = mgc.painter2D;
            p.strokeColor = resolvedStyle.color;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            // Screwdriver, top left to bottom right: thin shaft with a flat tip, a fat handle.
            p.lineWidth = 1.7f * k;
            p.BeginPath(); p.MoveTo(P(4.2f, 4.2f)); p.LineTo(P(13.2f, 13.2f)); p.Stroke();
            p.lineWidth = 2.6f * k;
            p.BeginPath(); p.MoveTo(P(3.2f, 3.2f)); p.LineTo(P(4.4f, 4.4f)); p.Stroke();
            p.lineWidth = 4.6f * k;
            p.BeginPath(); p.MoveTo(P(14.6f, 14.6f)); p.LineTo(P(19.6f, 19.6f)); p.Stroke();
            // Wrench, bottom left to top right: the handle, then the open jaw as a thick arc opening to the upper right.
            p.lineWidth = 3f * k;
            p.BeginPath(); p.MoveTo(P(4.5f, 19.5f)); p.LineTo(P(14.2f, 9.8f)); p.Stroke();
            p.lineWidth = 2.8f * k;
            p.BeginPath(); p.Arc(P(16.8f, 7.2f), 3.4f * k, Angle.Degrees(15f), Angle.Degrees(255f), ArcDirection.Clockwise); p.Stroke();
        }
    }
}
