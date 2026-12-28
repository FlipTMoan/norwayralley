using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>The central barrier between paired carriageways (<see cref="MedianBarrier"/>): drawn in the house material, solid on layer Buildings.</summary>
    public sealed partial class GameController
    {
        readonly Dictionary<TileKey, (GameObject go, Mesh draw, Mesh solid)> medianObjects = new Dictionary<TileKey, (GameObject, Mesh, Mesh)>();
        /// <summary>Each tile's drawn barrier pieces (the -previewPairs survey reads them).</summary>
        /// <summary>Each tile's runs the barrier was built from (the survey asks <see cref="MedianBarrier.Why"/> on them).</summary>
        readonly Dictionary<TileKey, List<RoadPolyline>> medianLines = new Dictionary<TileKey, List<RoadPolyline>>();
        readonly Dictionary<TileKey, List<(Unity.Mathematics.double2 a, Unity.Mathematics.double2 b)>> medianSegments = new Dictionary<TileKey, List<(Unity.Mathematics.double2, Unity.Mathematics.double2)>>();

        void BuildMedians(TileKey key, List<RoadPolyline> lines)
        {
            DropMedians(key);
            var draw = MedianBarrier.Build(lines, roads?.SurfacesFor(key), key.Origin, out var solid, out float metres, out var segments, key.Bounds);
            medianSegments[key] = segments;
            if (Application.isEditor) medianLines[key] = lines;   // the survey only: every road sample of a tile, ~1.5 MB each in central Oslo (2026-12-27)
            if (draw == null) return;
            if (!Application.isEditor) draw.UploadMeshData(true);   // only drawn: no copy kept in the heap
            var go = new GameObject("Median " + key) { layer = RallyLayers.Buildings, isStatic = true };
            go.transform.SetParent(world.Root, false);
            go.transform.position = FloatingOrigin.ToWorld(key.Origin, 0);
            if (solid != null) go.AddComponent<MeshCollider>().sharedMesh = solid;   // before the filter: beside one it would first cook the drawn mesh
            go.AddComponent<MeshFilter>().sharedMesh = draw;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = world.Style != null ? world.Style.BuildingMaterial : null;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; mr.receiveShadows = true;
            medianObjects[key] = (go, draw, solid);
            go.SetActive(roadsCarved.Contains(key));
            RallyLog.Info(FormattableString.Invariant($"overlay: {key} median barrier: {metres:0} m"));
        }

        void DropMedians(TileKey key)
        {
            medianSegments.Remove(key);
            medianLines.Remove(key);
            if (!medianObjects.TryGetValue(key, out var m)) return;
            Destroy(m.go); Destroy(m.draw); if (m.solid != null) Destroy(m.solid);
            medianObjects.Remove(key);
        }
    }
}
