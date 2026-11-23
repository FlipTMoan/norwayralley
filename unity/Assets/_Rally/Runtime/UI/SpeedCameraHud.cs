using System;
using System.Collections.Generic;
using System.Threading;
using Rally.Core;
using Rally.Geo;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.UI
{
    /// <summary>
    /// The speed-camera part of the HUD, built in code on the HUD's root (no shared UXML): a white screen flash, the ticket
    /// (headline + outcome, a few seconds, upper middle), the stage's running total under the pace-note box, the list of the
    /// stage's fines at the finish, and the road-webcam glimpse — a small non-blocking panel in the lower right corner for
    /// <see cref="WebcamSeconds"/> with the still and "camera → toward · road · Statens vegvesen". In the web build the still
    /// is an HTML <c>&lt;img&gt;</c> over the canvas (<see cref="WebcamDom"/>: the image host sends no CORS header); elsewhere
    /// its bytes are loaded into a texture. A failed image shows nothing.
    /// </summary>
    public sealed class SpeedCameraHud : IDisposable
    {
        public const float TicketSeconds = 4.5f, WebcamSeconds = 3f, FlashSeconds = 0.35f;
        static readonly Color Amber = new Color(1f, 0.77f, 0.25f), Red = new Color(1f, 0.36f, 0.27f);

        readonly VisualElement flash, ticket, webcam, finesList;
        readonly Label headline, outcome, detail, total, webcamCaption, listTitle;
        readonly Image webcamImage;
        readonly CancellationTokenSource cts = new CancellationTokenSource();
        Texture2D webcamTexture;
        float flashLeft, ticketLeft, webcamLeft;
        int webcamRequest;

        public SpeedCameraHud(VisualElement root)
        {
            flash = new VisualElement { name = "speedFlash", pickingMode = PickingMode.Ignore };
            Fill(flash.style); flash.style.backgroundColor = Color.white; flash.style.opacity = 0; flash.style.display = DisplayStyle.None;

            ticket = new VisualElement { name = "speedTicket", pickingMode = PickingMode.Ignore };
            var ts = ticket.style;
            ts.position = Position.Absolute; ts.top = Length.Percent(22); ts.left = 0; ts.right = 0; ts.alignItems = Align.Center; ts.display = DisplayStyle.None;
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.backgroundColor = new Color(0, 0, 0, 0.62f); box.style.paddingLeft = box.style.paddingRight = 18; box.style.paddingTop = box.style.paddingBottom = 8;
            box.style.borderTopLeftRadius = box.style.borderTopRightRadius = box.style.borderBottomLeftRadius = box.style.borderBottomRightRadius = 8; box.style.alignItems = Align.Center;
            headline = Text(box, 16, Color.white); outcome = Text(box, 22, Red); detail = Text(box, 11, Amber);
            ticket.Add(box);

            total = new Label { name = "speedTotal", pickingMode = PickingMode.Ignore };
            total.AddToClassList("drivingHud");
            var tt = total.style; tt.position = Position.Absolute; tt.top = 96; tt.right = 20; tt.fontSize = 12; tt.color = Red;

            finesList = new VisualElement { name = "speedFines", pickingMode = PickingMode.Ignore };
            var fl = finesList.style;
            fl.position = Position.Absolute; fl.top = Length.Percent(38); fl.left = Length.Percent(15); fl.right = Length.Percent(15); fl.alignItems = Align.Center;
            fl.backgroundColor = new Color(0, 0, 0, 0.6f); fl.paddingTop = fl.paddingBottom = 8; fl.paddingLeft = fl.paddingRight = 12; fl.display = DisplayStyle.None;
            listTitle = Text(finesList, 13, Amber);

            webcam = new VisualElement { name = "speedWebcam", pickingMode = PickingMode.Ignore };
            var ws = webcam.style;
            ws.position = Position.Absolute; ws.right = 16; ws.bottom = 64; ws.width = 320; ws.display = DisplayStyle.None;
            ws.backgroundColor = new Color(0, 0, 0, 0.72f); ws.paddingTop = ws.paddingBottom = ws.paddingLeft = ws.paddingRight = 4;
            webcamImage = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            webcamImage.style.height = 240;
            webcam.Add(webcamImage);
            webcamCaption = Text(webcam, 10, Color.white);

            root.Add(total); root.Add(finesList); root.Add(webcam); root.Add(ticket); root.Add(flash);
        }

        static void Fill(IStyle s) { s.position = Position.Absolute; s.left = 0; s.right = 0; s.top = 0; s.bottom = 0; }

        static Label Text(VisualElement parent, int size, Color c)
        {
            var l = new Label { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size; l.style.color = c; l.style.unityTextAlign = TextAnchor.MiddleCenter; l.style.whiteSpace = WhiteSpace.Normal;
            parent.Add(l);
            return l;
        }

        /// <summary>A camera fired: the screen flash and the ticket.</summary>
        public void Ticket(string head, string outcomeText, string detailText)
        {
            flashLeft = FlashSeconds;
            flash.style.display = DisplayStyle.Flex;
            headline.text = head; outcome.text = outcomeText; detail.text = detailText;
            ticketLeft = TicketSeconds;
            ticket.style.display = DisplayStyle.Flex;
        }

        /// <summary>The running total ("" hides it) and, at the finish, the stage's fines (an empty list hides it).</summary>
        public void SetFines(string totalText, IReadOnlyList<string> lines, bool showList)
        {
            total.text = totalText ?? "";
            bool show = showList && lines != null && lines.Count > 0;
            finesList.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            while (finesList.childCount > 1) finesList.RemoveAt(1);
            listTitle.text = totalText;
            foreach (var line in lines) Text(finesList, 11, Color.white).text = line;
        }

        /// <summary>The nearest road webcam's still for <see cref="WebcamSeconds"/>; nothing when the image cannot be had.</summary>
        public async void ShowWebcam(Webcam cam, double distance)
        {
            if (cam == null) return;
            string caption = $"{cam.Caption} · {distance / 1000:0.#} km away · Statens vegvesen";
            if (WebcamDom.Show(cam.ImageUrl, caption, (int)(WebcamSeconds * 1000))) return;
            int request = ++webcamRequest;
            try
            {
                var bytes = await Http.GetBytes(cam.ImageUrl, 10000, cts.Token);
                if (cts.IsCancellationRequested || request != webcamRequest) return;
                var tex = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "Webcam " + cam.Id };
                if (!tex.LoadImage(bytes)) { UnityEngine.Object.Destroy(tex); return; }
                if (webcamTexture != null) UnityEngine.Object.Destroy(webcamTexture);
                webcamTexture = tex;
                webcamImage.image = tex;
                webcamCaption.text = caption;
                webcamLeft = WebcamSeconds;
                webcam.style.display = DisplayStyle.Flex;
            }
            catch (Exception e) when (!cts.IsCancellationRequested) { RallyLog.Info($"webcams: {cam.Id} image unavailable ({e.Message})"); }
            catch (OperationCanceledException) { }
        }

        /// <summary>The webcam panel is up (tests, tools).</summary>
        public bool WebcamVisible => webcam.style.display == DisplayStyle.Flex;

        public void Update(float dt)
        {
            if (flashLeft > 0)
            {
                flashLeft -= dt;
                flash.style.opacity = Mathf.Clamp01(flashLeft / FlashSeconds) * 0.85f;
                if (flashLeft <= 0) flash.style.display = DisplayStyle.None;
            }
            if (ticketLeft > 0) { ticketLeft -= dt; if (ticketLeft <= 0) ticket.style.display = DisplayStyle.None; }
            if (webcamLeft > 0) { webcamLeft -= dt; if (webcamLeft <= 0) webcam.style.display = DisplayStyle.None; }
        }

        public void Dispose()
        {
            cts.Cancel();
            WebcamDom.Hide();
            flash.RemoveFromHierarchy(); ticket.RemoveFromHierarchy(); total.RemoveFromHierarchy(); finesList.RemoveFromHierarchy(); webcam.RemoveFromHierarchy();
            if (webcamTexture != null) UnityEngine.Object.Destroy(webcamTexture);
        }
    }
}
