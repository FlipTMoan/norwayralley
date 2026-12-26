using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>The scene as the farm work needs it, once a second (<see cref="FarmLayer.SetScene"/>).</summary>
    public struct FarmScene
    {
        /// <summary>The local time (Europe/Oslo).</summary>
        public DateTime Local;
        public bool Coastal;
        public float PrecipMmH;
        /// <summary>The season's snow (SnowCover.ShaderParams).</summary>
        public float4 Snow;
        /// <summary>The sun's height (degrees): under 2 the machines have their lights on.</summary>
        public float Sun;
        /// <summary>The phone budget, and QUALITY's share (QualityLadder.AnimalShare).</summary>
        public bool Phone; public float Share;
    }

    /// <summary>
    /// The worked fields: which of the planned ones are drawn, what they look like now and where the machine is. A field is one shared grid with its own
    /// numbers (Farm/Field.shader for the ground, Farm/Crop.shader for grain that stands), so the work moves on without a new mesh, texture or terrain tile. The state
    /// comes from <see cref="FieldYear"/> and the clock; rain holds the work where it began to fall.
    /// </summary>
    public sealed partial class FarmLayer
    {
        public const float FieldM = 430f, PhoneFieldM = 260f, CropM = 0.78f;
        public const int MaxFields = 9, PhoneFields = 4;

        /// <summary>A field near the camera: its year, its path, what is drawn of it.</summary>
        sealed class Worked
        {
            public FarmField F;
            public FieldYear Year;
            public readonly FieldPath[] Paths = new FieldPath[6];
            public FieldState State;
            public bool OnRoad, Shown;
            public int RoadVersion = -1;
            public float D;
            /// <summary>The local time the rain stopped the work at (MinValue: dry).</summary>
            public DateTime Held = DateTime.MinValue;
            public Vector4[] Ends;
            public MaterialPropertyBlock Block;
            public Bounds Bounds; public Utm33 BoundsAt;
            public double2[] Bales; public double[] BaleT;
            public FieldPath Path(FarmJob job) => Paths[(int)job] ??= new FieldPath(F, job);
        }

        readonly Dictionary<long, Worked> worked = new Dictionary<long, Worked>();
        readonly List<Worked> near = new List<Worked>(), drawn = new List<Worked>();
        Material fieldMat, cropMat;
        Mesh grid, crop;
        FarmScene scene;
        bool sceneSet;
        DateTime clock;
        float nextPick;

        /// <summary>The job a debug link asks for on the fields near the camera (None: the year decides).</summary>
        public FarmJob Force;

        /// <summary>How many fields are drawn, how far off, and how many machines. Pure, for tests.</summary>
        public static (int fields, float reach, int machines) FieldLimits(bool phone, float share)
            => (math.max(2, (int)((phone ? PhoneFields : MaxFields) * share)), phone ? PhoneFieldM : FieldM, phone ? (share < 1f ? 1 : 2) : share < 1f ? 2 : 4);

        public void SetScene(in FarmScene s) { scene = s; sceneSet = true; }

        FieldYear YearOf(Worked w)
        {
            if (w.Year != null && w.Year.Year == scene.Local.Year) return w.Year;
            var ll = Proj.ToLatLon(new Utm33(w.F.Origin.x, w.F.Origin.y));
            return w.Year = new FieldYear(w.F.Id, w.F.Crop, scene.Local.Year, ll.Lat, w.F.Height, scene.Coastal, job => w.Path(job).Seconds);
        }

        /// <summary>What a field is at now; for a debug link the asked work, a third done when the link was opened.</summary>
        FieldState StateOf(Worked w, DateTime local)
        {
            if (Force != FarmJob.None && ForceFits(w))
            {
                double all = w.Path(Force).Seconds, t = all * 0.33 + (local - scene.Local.Date).TotalSeconds % (all * 0.5);
                return new FieldState { Job = Force, Elapsed = t, Working = true, Moving = true, Before = Force == FarmJob.Plough ? FieldLook.Stubble : Force == FarmJob.Harrow ? FieldLook.Soil : Force == FarmJob.Combine ? FieldLook.Ripe : Force == FarmJob.Bale ? (w.F.Crop == Crop.Grain ? FieldLook.Straw : FieldLook.Swath) : FieldLook.Green, After = Force == FarmJob.Plough ? FieldLook.Soil : Force == FarmJob.Harrow ? FieldLook.Tilth : Force == FarmJob.Combine ? FieldLook.Straw : Force == FarmJob.Mow ? FieldLook.Swath : w.F.Crop == Crop.Grain ? FieldLook.Stubble : FieldLook.Shorn };
            }
            var s = YearOf(w).At(local);
            if (s.Job == FarmJob.None) { w.Held = DateTime.MinValue; return s; }
            // Wet weather: the work stays where it was when the rain came (a field first seen in rain: where the day began).
            if (FarmRules.TooWet(s.Job, scene.PrecipMmH))
            {
                if (w.Held == DateTime.MinValue) w.Held = w.Shown ? local : local.Date;
                s = w.Year.At(w.Held); s.Working = s.Moving = false;
            }
            else w.Held = DateTime.MinValue;
            return s;
        }

        bool ForceFits(Worked w) => w.D < 260f;

        /// <summary>Picks the fields to draw (twice a second), nearest first, those at work before the rest.</summary>
        void PickFields(double2 eye)
        {
            var (cap, reach, _) = FieldLimits(scene.Phone, scene.Share);
            int version = world.Roads != null ? world.Roads.Version : 0;
            near.Clear();
            int fresh = 0;   // a field's year is worked out once (its paths' lengths): a few at a time
            foreach (var plan in plans.Values)
            {
                if (!plan.Done) continue;
                foreach (var f in plan.Tile.Fields)
                {
                    float d = (float)math.distance(f.Origin, eye) - 90f;
                    if (d > reach) continue;
                    if (!worked.TryGetValue(f.Id, out var w)) worked[f.Id] = w = new Worked { F = f };
                    w.D = math.max(d, 0f);
                    if (w.RoadVersion != version) { w.RoadVersion = version; w.OnRoad = !Clear(f); }
                    if (w.OnRoad) { w.Shown = false; continue; }
                    if (w.Year == null && Force == FarmJob.None && fresh++ >= 3) { nextPick = 0f; continue; }
                    w.State = StateOf(w, scene.Local);
                    if (w.State.Job == FarmJob.None && w.State.After == FieldLook.Green && !w.State.Bales) { w.Shown = false; continue; }
                    if (SnowCover.CoverFromParams(scene.Snow, f.Height) > 0.9f) { w.Shown = false; continue; }
                    near.Add(w);
                }
            }
            near.Sort((a, b) => (a.D - (a.State.Job != FarmJob.None ? 150f : 0f)).CompareTo(b.D - (b.State.Job != FarmJob.None ? 150f : 0f)));
            drawn.Clear();
            for (int i = 0; i < near.Count; i++) { bool show = i < cap; near[i].Shown = show; if (show) drawn.Add(near[i]); }
        }

        bool Clear(FarmField f)
        {
            for (int i = 0; i < FarmField.Rows; i += 3)
            {
                float v = f.VMin + i * f.VStep;
                if (!ClearOfRoads(world.Roads, f.At(f.Ends[i].x, v), 2f) || !ClearOfRoads(world.Roads, f.At(f.Ends[i].y, v), 2f)) return false;
                if ((i == 0 || i == FarmField.Rows - 3) && !ClearOfRoads(world.Roads, f.At((f.Ends[i].x + f.Ends[i].y) * 0.5f, v), 2f)) return false;
            }
            return true;
        }

        static readonly int AtId = Shader.PropertyToID("_FieldAt"), RowsId = Shader.PropertyToID("_FieldRows"), EndsId = Shader.PropertyToID("_FieldEnds"), WorkId = Shader.PropertyToID("_FieldWork"), LookId = Shader.PropertyToID("_FieldLook"),
            HeadId = Shader.PropertyToID("_FieldHead"), FadeId = Shader.PropertyToID("_FieldFade"), LampId = Shader.PropertyToID("_FieldLamp");

        /// <summary>Draws the fields and their machines (once a frame).</summary>
        /// <param name="local">the clock now, to the millisecond</param>
        public void DrawFields(float3 eye, DateTime local, float dt)
        {
            if (!sceneSet) return;
            clock = local;
            if (Time.unscaledTime >= nextPick) { nextPick = Time.unscaledTime + 0.5f; long t0 = FrameProbe.Start(); PickFields(Utm(eye)); FrameProbe.Stop(".farms.pick", t0); }
            BeginMachines();
            if (drawn.Count > 0 && EnsureFields())
            {
                var (_, reach, machines) = FieldLimits(scene.Phone, scene.Share);
                foreach (var w in drawn)
                {
                    if (w.State.Job != FarmJob.None) w.State = StateOf(w, w.Held == DateTime.MinValue ? local : scene.Local);
                    DrawField(w, reach);
                    AddMachines(w, ref machines, dt);
                }
            }
            DrawMachines(eye);
        }

        void DrawField(Worked w, float reach)
        {
            var f = w.F; var s = w.State;
            if (w.Block == null)
            {
                w.Block = new MaterialPropertyBlock(); w.Ends = new Vector4[FarmField.Rows / 2];
                for (int i = 0; i < w.Ends.Length; i++) w.Ends[i] = new Vector4(f.Ends[2 * i].x, f.Ends[2 * i].y, f.Ends[2 * i + 1].x, f.Ends[2 * i + 1].y);
                w.Block.SetVectorArray(EndsId, w.Ends);
                w.Block.SetVector(RowsId, new Vector4(f.VMin, f.VStep, 0f, FarmRules.Rand(f.Id, 5) * 100f));
            }
            var at = FloatingOrigin.ToWorldXZ(new Utm33(f.Origin.x, f.Origin.y));
            w.Block.SetVector(AtId, new Vector4(at.x, at.y, f.U.x, f.U.y));
            var job = s.Job != FarmJob.None ? s.Job : s.After == FieldLook.Soil ? FarmJob.Plough : s.After == FieldLook.Tilth ? FarmJob.Harrow : s.After == FieldLook.Swath ? FarmJob.Mow : s.After == FieldLook.Shorn ? FarmJob.Bale : FarmJob.Combine;
            var path = w.Path(job);
            float head = 1f; var work = new Vector4(-1e6f, 0f, 1f, 0f);
            var lamp = Vector4.zero; float lit = 0f;
            if (s.Job != FarmJob.None)
            {
                var m = path.At(s.Elapsed);
                bool first = m.Pass == 0;
                if (s.Working && scene.Sun < 2f) { lamp = new Vector4(m.Pos.x, m.Pos.y, math.cos(m.Heading), math.sin(m.Heading)); lit = math.saturate((2f - scene.Sun) / 5f); }
                // Combine, mower and baler open the field with a round along its edge; plough and harrow finish with it, in the last minutes.
                bool opens = s.Job == FarmJob.Combine || s.Job == FarmJob.Mow || s.Job == FarmJob.Bale;
                head = opens ? 1f : math.saturate((float)((s.Elapsed - path.Seconds + 240.0) / 240.0));
                work = first ? new Vector4(path.RowV(m.Row) - path.Gang.Width * 0.5f, path.Gang.Width, m.Dir, m.ToolU) : new Vector4(1e6f, 0f, 1f, 0f);
            }
            else if (s.After == FieldLook.Ripe) head = 0f;
            else work = new Vector4(1e6f, path.Gang.Width, 1f, 0f);
            work.y = work.y > 0f ? work.y : s.Job != FarmJob.None ? path.Gang.Width : 0f;
            // Sown soil turns green again over its last twelve days, short grass over its last ten.
            float strength = s.Job != FarmJob.None ? 1f : s.After == FieldLook.Tilth ? math.saturate((FieldYear.SproutDays - s.Age) / 12f) : s.After == FieldLook.Shorn ? math.saturate((FieldYear.SproutDays - s.Age) / 10f) : 1f;
            w.Block.SetVector(WorkId, work);
            w.Block.SetVector(LookId, new Vector4((float)s.Before, (float)s.After, head, strength));
            w.Block.SetVector(HeadId, new Vector4(FieldPath.Headland, FieldPath.Side, CropM, path.RowV(0)));
            w.Block.SetVector(FadeId, new Vector4(reach * 0.8f, reach + 90f, lit, 0f)); w.Block.SetVector(LampId, lamp);
            if (w.BoundsAt.E != FloatingOrigin.Origin.E || w.BoundsAt.N != FloatingOrigin.Origin.N || w.Bounds.size.x == 0f)
            {
                float r = f.Reach + 5f;
                w.Bounds = new Bounds(new Vector3(at.x, f.Height, at.y), new Vector3(2 * r, 80f, 2 * r)); w.BoundsAt = FloatingOrigin.Origin;
            }
            var rp = new RenderParams(fieldMat) { worldBounds = w.Bounds, matProps = w.Block, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off };
            Graphics.RenderMesh(rp, grid, 0, Matrix4x4.identity);
            bool stands = s.Job == FarmJob.Combine || s.Job == FarmJob.None && s.After == FieldLook.Ripe;
            if (!stands) return;
            rp.material = cropMat;
            Graphics.RenderMesh(rp, crop, 0, Matrix4x4.identity);
        }

        bool EnsureFields()
        {
            if (fieldMat != null) return cropMat != null;
            fieldMat = Make("Farm/Field", "Field"); cropMat = Make("Farm/Crop", "Crop");
            if (fieldMat == null || cropMat == null) { RallyLog.Warn("farms: the field shaders are missing"); return false; }
            grid = GridMesh(); crop = CropMesh();
            return true;
        }

        const int Columns = 33;

        /// <summary>The ground's grid: <see cref="FarmField.Rows"/> rows of <see cref="Columns"/> points over the unit square.</summary>
        public static Mesh GridMesh()
        {
            var p = new List<Vector3>(); var t = new List<int>();
            Top(p, t, 0f);
            return Finish("Field grid", p, null, t);
        }

        static void Top(List<Vector3> p, List<int> t, float y)
        {
            for (int j = 0; j < FarmField.Rows; j++) for (int i = 0; i < Columns; i++) p.Add(new Vector3(i / (Columns - 1f), y, j / (FarmField.Rows - 1f)));
            for (int j = 0; j + 1 < FarmField.Rows; j++)
                for (int i = 0; i + 1 < Columns; i++)
                {
                    // u runs along (cos, sin), v to its left: seen from above that is the same way round as x and z.
                    int a = j * Columns + i, b = a + 1, c = a + Columns, d = c + 1;
                    t.Add(a); t.Add(c); t.Add(d); t.Add(a); t.Add(d); t.Add(b);
                }
        }

        /// <summary>The standing crop: the grid as its top, four walls, and the front in two halves (part 2: z 0 the side the tool came from).</summary>
        public static Mesh CropMesh()
        {
            var p = new List<Vector3>(); var part = new List<Vector2>(); var t = new List<int>();
            Top(p, t, 1f);
            while (part.Count < p.Count) part.Add(new Vector2(0f, 0f));
            void Strip(int n, float kind, Func<int, Vector3> at)
            {
                int b = p.Count;
                for (int i = 0; i < n; i++) { var q = at(i); p.Add(new Vector3(q.x, 0f, q.z)); p.Add(new Vector3(q.x, 1f, q.z)); part.Add(new Vector2(kind, 0f)); part.Add(new Vector2(kind, 0f)); }
                for (int i = 0; i + 1 < n; i++) { int k = b + 2 * i; t.Add(k); t.Add(k + 1); t.Add(k + 3); t.Add(k); t.Add(k + 3); t.Add(k + 2); }
            }
            for (int s = 0; s < 2; s++)
            {
                int e = s;
                Strip(Columns, 1f, i => new Vector3(i / (Columns - 1f), 0f, e)); Strip(FarmField.Rows, 1f, i => new Vector3(e, 0f, i / (FarmField.Rows - 1f)));
            }
            Strip(2 * Columns, 2f, i => new Vector3((i % Columns) / (Columns - 1f), 0f, i / Columns));
            return Finish("Field crop", p, part, t);
        }

        static Mesh Finish(string name, List<Vector3> p, List<Vector2> part, List<int> t)
        {
            var m = new Mesh { name = name };
            m.SetVertices(p); if (part != null) m.SetUVs(0, part);
            m.SetTriangles(t, 0); m.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f); m.UploadMeshData(true);
            return m;
        }

        void DropFields(FarmTile tile) { foreach (var f in tile.Fields) if (worked.TryGetValue(f.Id, out var w)) { worked.Remove(f.Id); near.Remove(w); drawn.Remove(w); } }

        void DisposeFields()
        {
            worked.Clear(); near.Clear(); drawn.Clear();
            foreach (var o in new UnityEngine.Object[] { fieldMat, cropMat, grid, crop }) if (o != null) RallyObjects.Destroy(o);
            fieldMat = cropMat = null; grid = crop = null;
            DisposeMachines();
        }

        /// <summary>A line on the fields near the camera, for the log and the survey.</summary>
        public string Report()
        {
            var sb = new System.Text.StringBuilder($"{near.Count} fields to see, {drawn.Count} drawn:");
            foreach (var w in drawn) sb.Append(FormattableString.Invariant($" {w.F.Crop} {(w.State.Job == FarmJob.None ? w.State.After.ToString() : w.State.Job + (w.State.Working ? "" : " (standing)"))} {w.State.Elapsed / 60:0} min {w.D:0} m;"));
            int birds = 0; foreach (var kv in batches) if (kv.Key >= 100) birds += kv.Value.N;
            sb.Append($" {MachinesDrawn} machines, {birds} birds behind the plough");
            return sb.ToString();
        }

        /// <summary>The fields drawn now with a machine at work: the field and the machine's place (survey, pictures).</summary>
        public IEnumerable<(FarmField f, FarmJob job, double2 at, FieldState state)> AtWork()
        {
            foreach (var w in drawn)
                if (w.State.Job != FarmJob.None && w.State.Working) { var m = w.Path(w.State.Job).At(w.State.Elapsed); yield return (w.F, w.State.Job, w.F.At(m.Pos.x, m.Pos.y), w.State); }
        }
        /// <summary>The fields drawn now.</summary>
        public IEnumerable<(FarmField f, FieldState state)> Drawn() { foreach (var w in drawn) yield return (w.F, w.State); }
    }
}
