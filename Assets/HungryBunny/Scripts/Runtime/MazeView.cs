using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HungryBunny
{
    /// <summary>
    /// Builds the garden (floor, hedges, margin and decor) from mazes.json and the kit files, and plays the
    /// hedge-shift wave from transition.json. One pool of 375 hedge objects is re-used for all three mazes.
    /// </summary>
    public sealed class MazeView : MonoBehaviour
    {
        sealed class Cell
        {
            public GameObject floor, hedge;
            public MeshFilter floorMF, hedgeMF;
            public BoxCollider col;
            public Transform skirt;
            public Vector3 skirtBase = Vector3.one;
        }

        sealed class Spec
        {
            public Mesh mesh;
            public float rotY, scaleY;
            public Vector2 off;
        }

        const float SinkDepth = -0.95f;

        List<MazeDef> mazes;
        readonly Cell[,] cells = new Cell[G.Rows, G.Cols];
        Spec[][,] specs;
        readonly Dictionary<string, Mesh> floorMeshes = new Dictionary<string, Mesh>();
        readonly Dictionary<string, Mesh> marginMeshes = new Dictionary<string, Mesh>();
        MeshFilter marginMF;
        Transform floorRoot, hedgeRoot, decorRoot;
        GameObject[] decorGroups;
        Rig[] clocks;
        int current = -1;
        bool shifting, swapped;
        int shiftFrom, shiftTo;

        /// <summary>Prefabs for one grid cell (set by GameBootstrap from the scene's prefab references).
        /// HedgeCell: MeshFilter + MeshRenderer + BoxCollider. FloorTile: MeshFilter + MeshRenderer.
        /// The mesh of every instance is set per maze at run time.</summary>
        public GameObject hedgePrefab, floorPrefab;

        public int CurrentMaze { get { return current; } }
        public Rig ActiveClock { get { return current >= 0 ? clocks[current] : null; } }
        public MazeDef Maze(int i) { return mazes[i]; }
        public ThemeDef Theme(int i) { return ThemeDef.Get(mazes[i].theme); }

        // ------------------------------------------------------------------ build

        public void Build(List<MazeDef> list)
        {
            mazes = list;
            floorRoot = Child("Floor");
            hedgeRoot = Child("Hedges");
            decorRoot = Child("Decor");

            var skirtDef = AssetDefs.Resolve(Design.Load("kit_HedgeBlock"), "A").Find(p => p.name == "hedge_shadow");
            for (int r = 0; r < G.Rows; r++)
            {
                for (int c = 0; c < G.Cols; c++)
                {
                    var cell = new Cell();
                    cell.floor = MakeCell(floorPrefab, "Floor_" + c + "_" + r, floorRoot, false);
                    cell.floor.transform.localPosition = G.Tile(c, r);
                    cell.floorMF = cell.floor.GetComponent<MeshFilter>();

                    cell.hedge = MakeCell(hedgePrefab, "Hedge_" + c + "_" + r, hedgeRoot, true);
                    cell.hedge.transform.localPosition = G.Tile(c, r);
                    cell.hedgeMF = cell.hedge.GetComponent<MeshFilter>();
                    cell.col = cell.hedge.GetComponent<BoxCollider>();
                    var sk = PartBuilder.CreatePartObject(skirtDef, cell.hedge.transform, Matrix4x4.identity);
                    sk.name = "skirt";
                    cell.skirt = sk.transform;
                    cell.skirtBase = skirtDef.scale;
                    cell.hedge.SetActive(false);
                    cells[r, c] = cell;
                }
            }

            BuildFloorMeshes();
            BuildHedgeSpecs();
            BuildMargins();

            var margin = new GameObject("Margin");
            margin.transform.SetParent(transform, false);
            marginMF = margin.AddComponent<MeshFilter>();
            var mr = margin.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MaterialLib.VertexColor();

            BuildDecor();
        }

        /// <summary>One grid cell: an instance of the prefab, or the same components built in code if no prefab is set.</summary>
        static GameObject MakeCell(GameObject prefab, string name, Transform parent, bool collider)
        {
            GameObject go;
            if (prefab != null)
            {
                go = Instantiate(prefab, parent, false);
            }
            else
            {
                go = new GameObject();
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>();
                go.AddComponent<MeshRenderer>().sharedMaterial = MaterialLib.VertexColor();
                if (collider)
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.size = new Vector3(1f, 1.3f, 1f);
                    bc.center = new Vector3(0f, 0.65f, 0f);
                }
            }
            go.name = name;
            return go;
        }

        Transform Child(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        static Func<Color, Color> Combine(Func<Color, Color> a, Func<Color, Color> b)
        {
            return c => b(a(c));
        }

        void BuildFloorMeshes()
        {
            var path = Design.Load("kit_PathTile");
            var grass = Design.Load("kit_GrassTile");
            foreach (var m in mazes)
            {
                var th = ThemeDef.Get(m.theme);
                var remap = th.Remap();
                foreach (var kind in new[] { "Path", "Grass" })
                {
                    foreach (var v in new[] { "A", "B" })
                    {
                        string key = m.theme + "|" + kind + "|" + v;
                        if (floorMeshes.ContainsKey(key)) continue;
                        var parts = AssetDefs.Resolve(kind == "Path" ? path : grass, v);
                        floorMeshes[key] = MeshBaker.Bake(new[] { new MeshBaker.Entry { parts = parts, tint = remap } }, "HB_" + key, null);
                    }
                }
            }
        }

        static int Hash(int c, int r)
        {
            return (int)(((long)c * 73856093L ^ (long)r * 19349663L) % 1000L);
        }

        static Color HsvShift(Color c, float dh, float ds, float dv)
        {
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            h = Mathf.Repeat(h + dh, 1f);
            s = Mathf.Clamp01(s + ds);
            v = Mathf.Clamp01(v + dv);
            var r = Color.HSVToRGB(h, s, v);
            r.a = 1f;
            return r;
        }

        void BuildHedgeSpecs()
        {
            var hedgeKit = Design.Load("kit_HedgeBlock");
            var borderKit = Design.Load("kit_BorderHedge");
            specs = new Spec[mazes.Count][,];
            for (int m = 0; m < mazes.Count; m++)
            {
                specs[m] = new Spec[G.Rows, G.Cols];
                var th = ThemeDef.Get(mazes[m].theme);
                var remap = th.Remap();
                var variantCache = new Dictionary<string, List<PartDef>>();
                string[,] chosen = new string[G.Rows, G.Cols];
                for (int r = 0; r < G.Rows; r++)
                {
                    for (int c = 0; c < G.Cols; c++)
                    {
                        if (!mazes[m].IsWall(c, r)) continue;
                        var rnd = new System.Random(m * 100003 + r * 131 + c * 7 + 17);
                        bool border = c == 0 || c == G.Cols - 1 || r == G.Rows - 1;
                        string variant;
                        float rotY = 90f * rnd.Next(0, 4);
                        if (border) variant = th.borderVariant;
                        else
                        {
                            variant = PickVariant(rnd);
                            // never put the same variant with the same rotation next to itself
                            for (int tries = 0; tries < 6; tries++)
                            {
                                string id = variant + rotY;
                                bool clash = (c > 0 && chosen[r, c - 1] == id) || (r > 0 && chosen[r - 1, c] == id);
                                if (!clash) break;
                                rotY = 90f * rnd.Next(0, 4);
                                if (tries > 2) variant = PickVariant(rnd);
                            }
                        }
                        chosen[r, c] = variant + rotY;

                        string key = (border ? "B" : "H") + variant;
                        List<PartDef> baseParts;
                        if (!variantCache.TryGetValue(key, out baseParts))
                        {
                            baseParts = AssetDefs.Resolve(border ? borderKit : hedgeKit, variant);
                            variantCache[key] = baseParts;
                        }
                        var parts = new List<PartDef>();
                        foreach (var p in baseParts)
                        {
                            var q = p.Clone();
                            if (q.name.StartsWith("leaf_clump") || q.name.StartsWith("flower_"))
                            {
                                q.pos += new Vector3(Rand(rnd, -0.05f, 0.05f), 0f, Rand(rnd, -0.05f, 0.05f));
                                q.scale *= Rand(rnd, 0.85f, 1.2f);
                                q.rot = new Vector3(q.rot.x, Rand(rnd, 0f, 360f), q.rot.z);
                            }
                            else if (q.name == "hedge_top" || q.name == "border_top")
                            {
                                q.rot += new Vector3(0f, Rand(rnd, -20f, 20f), 0f);
                            }
                            parts.Add(q);
                        }
                        float dh = Rand(rnd, -0.01f, 0.01f), ds = Rand(rnd, -0.03f, 0.03f), dv = Rand(rnd, -0.05f, 0.05f);
                        Func<Color, Color> tint = col => HsvShift(remap(col), dh, ds, dv);
                        var s = new Spec();
                        s.mesh = MeshBaker.Bake(new[] { new MeshBaker.Entry { parts = parts, tint = tint } }, "HB_hedge_" + m + "_" + c + "_" + r, null);
                        s.rotY = rotY;
                        s.scaleY = Rand(rnd, border ? 0.96f : 0.95f, border ? 1.06f : 1.05f);
                        s.off = new Vector2(Rand(rnd, -0.01f, 0.01f), Rand(rnd, -0.01f, 0.01f));
                        specs[m][r, c] = s;
                    }
                }
            }
        }

        static string PickVariant(System.Random rnd)
        {
            double x = rnd.NextDouble();
            return x < 0.40 ? "A" : x < 0.75 ? "B" : "C";
        }

        static float Rand(System.Random rnd, float a, float b)
        {
            return a + (float)rnd.NextDouble() * (b - a);
        }

        void BuildMargins()
        {
            var grass = Design.Load("kit_GrassTile");
            var pa = AssetDefs.Resolve(grass, "A");
            var pb = AssetDefs.Resolve(grass, "B");
            foreach (var m in mazes)
            {
                if (marginMeshes.ContainsKey(m.theme)) continue;
                var remap = ThemeDef.Get(m.theme).Remap();
                var entries = new List<MeshBaker.Entry>();
                for (int r = -5; r <= G.Rows + 4; r++)
                {
                    for (int c = -6; c <= G.Cols + 5; c++)
                    {
                        if (r >= 0 && r < G.Rows && c >= 0 && c < G.Cols) continue;
                        float rot = 90f * (Mathf.Abs(c * 7 + r * 13) % 4);
                        entries.Add(new MeshBaker.Entry
                        {
                            parts = ((c + r) & 1) == 0 ? pa : pb,
                            matrix = Matrix4x4.TRS(G.Tile(c, r), Quaternion.Euler(0f, rot, 0f), Vector3.one),
                            tint = remap
                        });
                    }
                }
                marginMeshes[m.theme] = MeshBaker.Bake(entries, "HB_margin_" + m.theme, null);
            }
        }

        // ------------------------------------------------------------------ decor

        void BuildDecor()
        {
            decorGroups = new GameObject[mazes.Count];
            clocks = new Rig[mazes.Count];
            var flower = Design.Load("kit_Flower");
            var bush = Design.Load("kit_SmallBush");
            var mushroom = Design.Load("kit_Mushroom");
            var rocks = Design.Load("kit_Rocks");
            var pathKit = Design.Load("kit_PathTile");
            var decals = pathKit.Obj("decals");
            for (int m = 0; m < mazes.Count; m++)
            {
                var group = new GameObject("Decor_Maze" + (m + 1));
                group.transform.SetParent(decorRoot, false);
                decorGroups[m] = group;
                var entries = new List<MeshBaker.Entry>();
                var rnd = new System.Random(900 + m);
                foreach (var d in mazes[m].decor)
                {
                    Vector3 pos = G.Tile(d.tile.x, d.tile.y);
                    float rot = d.rotY;
                    switch (d.type)
                    {
                        case "Flower":
                            {
                                var parts = AssetDefs.Resolve(flower, d.variant ?? "Pink");
                                int count = 3;
                                for (int k = 0; k < count; k++)
                                {
                                    float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                                    float dist = k == 0 ? 0f : Rand(rnd, 0.12f, 0.2f);
                                    var off = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                                    float sc = Rand(rnd, 0.85f, 1.25f) * 1.2f;
                                    entries.Add(new MeshBaker.Entry
                                    {
                                        parts = parts,
                                        matrix = Matrix4x4.TRS(pos + off, Quaternion.Euler(0f, Rand(rnd, 0f, 360f), 0f), Vector3.one * sc)
                                    });
                                }
                                break;
                            }
                        case "SmallBush":
                        case "Mushroom":
                        case "Rocks":
                            {
                                var kit = d.type == "SmallBush" ? bush : d.type == "Mushroom" ? mushroom : rocks;
                                var parts = AssetDefs.Resolve(kit, d.variant);
                                entries.Add(new MeshBaker.Entry
                                {
                                    parts = parts,
                                    matrix = Matrix4x4.TRS(pos, Quaternion.Euler(0f, Rand(rnd, 0f, 360f), 0f), Vector3.one)
                                });
                                break;
                            }
                        case "PathTile.Pebbles":
                        case "PathTile.Petals":
                            {
                                var dd = decals.Obj(d.type.Substring(d.type.IndexOf('.') + 1));
                                var parts = AssetDefs.ParseParts(dd.Arr("parts"));
                                entries.Add(new MeshBaker.Entry
                                {
                                    parts = parts,
                                    matrix = Matrix4x4.TRS(pos, Quaternion.Euler(0f, Rand(rnd, 0f, 360f), 0f), Vector3.one)
                                });
                                break;
                            }
                        case "GardenClock":
                            {
                                var rig = Rigs.Create("kit_GardenClock", null, group.transform, "GardenClock");
                                rig.root.transform.position = pos;
                                rig.root.transform.rotation = Quaternion.Euler(0f, rot, 0f);
                                rig.player.Play("pendulum_idle", 0f);
                                rig.player.OnClipEnd = clip =>
                                {
                                    if (clip == "chime_shake") rig.player.Play("pendulum_idle", 0.15f);
                                };
                                clocks[m] = rig;
                                break;
                            }
                        case "Butterfly":
                            {
                                var rig = Rigs.Create("kit_Butterfly", d.variant ?? "PinkViolet", group.transform, "Butterfly");
                                rig.root.transform.position = pos;
                                rig.player.PlayOverlay("flap");
                                rig.player.PlayOverlay("flight");
                                break;
                            }
                    }
                }
                var mesh = MeshBaker.Bake(entries, "HB_decor_" + m, null);
                var go = new GameObject("StaticDecor");
                go.transform.SetParent(group.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = MaterialLib.VertexColor();
                group.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ layout

        public Vector3 TileWorld(Vector2Int t) { return G.Tile(t.x, t.y); }

        public void ApplyLayout(int m)
        {
            current = m;
            var maze = mazes[m];
            var th = ThemeDef.Get(maze.theme);
            for (int r = 0; r < G.Rows; r++)
            {
                for (int c = 0; c < G.Cols; c++)
                {
                    var cell = cells[r, c];
                    bool wall = maze.IsWall(c, r);
                    SetFloor(cell, th, wall, c, r);
                    if (wall) SetHedge(cell, m, c, r, 0f, 0f, 1f);
                    else cell.hedge.SetActive(false);
                }
            }
            marginMF.sharedMesh = marginMeshes[maze.theme];
            for (int i = 0; i < decorGroups.Length; i++) decorGroups[i].SetActive(i == m);
        }

        void SetFloor(Cell cell, ThemeDef th, bool wall, int c, int r)
        {
            string key = th.name + "|" + (wall ? "Grass" : "Path") + "|" + (((c + r) & 1) == 0 ? "A" : "B");
            cell.floorMF.sharedMesh = floorMeshes[key];
        }

        void SetHedge(Cell cell, int m, int c, int r, float y, float rotZ, float skirtScale)
        {
            var s = specs[m][r, c];
            cell.hedge.SetActive(true);
            cell.hedgeMF.sharedMesh = s.mesh;
            var tr = cell.hedge.transform;
            tr.localPosition = G.Tile(c, r) + new Vector3(s.off.x, y, s.off.y);
            tr.localRotation = Quaternion.Euler(0f, s.rotY, rotZ);
            tr.localScale = new Vector3(1f, s.scaleY, 1f);
            cell.col.enabled = true;
            cell.skirt.localScale = cell.skirtBase * Mathf.Max(0.001f, skirtScale);
        }

        // ------------------------------------------------------------------ shift wave

        public void BeginShift(int from, int to)
        {
            shiftFrom = from;
            shiftTo = to;
            swapped = false;
            shifting = true;
        }

        /// <summary>Drives the wave. t is the transition time in seconds (0 to 1.6).</summary>
        public void UpdateShift(float t)
        {
            if (!shifting) return;
            if (!swapped && t >= 0.88f)
            {
                SwapHidden(shiftTo);
                swapped = true;
            }
            int m = swapped ? shiftTo : shiftFrom;
            var maze = mazes[m];
            for (int r = 0; r < G.Rows; r++)
            {
                for (int c = 0; c < G.Cols; c++)
                {
                    if (!maze.IsWall(c, r)) continue;
                    var cell = cells[r, c];
                    float rad = Mathf.Sqrt((c - 12f) * (c - 12f) + (r - 7f) * (r - 7f)) / 13.89f;
                    float jit = (Hash(c, r) / 1000f - 0.5f) * 0.06f;
                    float y, prog, tStart;
                    if (!swapped)
                    {
                        tStart = 0.25f + 0.35f * rad + jit;
                        prog = Mathf.Clamp01((t - tStart) / 0.25f);
                        y = Mathf.Lerp(0f, SinkDepth, Easing.Apply("easeIn", prog));
                    }
                    else
                    {
                        tStart = 0.90f + 0.35f * rad + jit;
                        prog = Mathf.Clamp01((t - tStart) / 0.30f);
                        y = Mathf.LerpUnclamped(SinkDepth, 0f, Easing.Apply("back", prog));
                    }
                    float rotZ = 0f;
                    if (prog > 0f && prog < 1f) rotZ = Mathf.Sin((t - tStart) * 20f * Mathf.PI * 2f) * 4f * (1f - prog);
                    float skirt = 1f - Mathf.Clamp01(-y / -SinkDepth);
                    SetHedge(cell, m, c, r, y, rotZ, skirt);
                }
            }
        }

        void SwapHidden(int to)
        {
            current = to;
            var maze = mazes[to];
            var th = ThemeDef.Get(maze.theme);
            for (int r = 0; r < G.Rows; r++)
            {
                for (int c = 0; c < G.Cols; c++)
                {
                    var cell = cells[r, c];
                    bool wall = maze.IsWall(c, r);
                    SetFloor(cell, th, wall, c, r);
                    if (wall) SetHedge(cell, to, c, r, SinkDepth, 0f, 0.001f);
                    else cell.hedge.SetActive(false);
                }
            }
            marginMF.sharedMesh = marginMeshes[maze.theme];
            for (int i = 0; i < decorGroups.Length; i++) decorGroups[i].SetActive(i == to);
        }

        public void EndShift()
        {
            if (!shifting) return;
            shifting = false;
            ApplyLayout(shiftTo);
        }

        public bool IsWallAt(int col, int row)
        {
            return current >= 0 && mazes[current].IsWall(col, row);
        }
    }

    /// <summary>Factory that builds a live rig (parts + clips + expressions) from an asset file.</summary>
    public static class Rigs
    {
        public static Rig Create(string file, string variant, Transform parent, string name = null, string clipsFile = null)
        {
            var asset = Design.Load(file);
            var defs = AssetDefs.Resolve(asset, variant);
            var rig = PartBuilder.BuildLive(name ?? asset.Str("asset", file), defs, parent);
            List<object> clips = clipsFile != null ? Design.Load(clipsFile).Arr("clips") : asset.Arr("clips");
            var player = rig.root.AddComponent<ClipPlayer>();
            player.Init(rig, ClipDef.ParseList(clips), asset.Obj("expressions"));
            rig.player = player;
            return rig;
        }
    }
}
