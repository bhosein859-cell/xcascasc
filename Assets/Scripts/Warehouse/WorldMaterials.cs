using System.Collections.Generic;
using UnityEngine;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// Cached URP materials + primitive helpers + procedural textures.
    /// Everything in the world is generated from primitives with PBR-ish URP materials,
    /// which keeps the repository free of binary art while still looking like a real DC.
    /// </summary>
    public static class WorldMaterials
    {
        static readonly Dictionary<string, Material> _cache = new Dictionary<string, Material>();
        static Shader _lit;

        static Shader Lit
        {
            get
            {
                if (_lit == null)
                {
                    _lit = Shader.Find("Universal Render Pipeline/Lit");
                    if (_lit == null) _lit = Shader.Find("Standard");
                }
                return _lit;
            }
        }

        static void SetMainColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        public static Material Get(Color c, float smooth = 0.35f, float metallic = 0f)
        {
            string key = $"s{c.r:0.00},{c.g:0.00},{c.b:0.00},{c.a:0.00}_{smooth:0.00}_{metallic:0.00}";
            if (_cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Lit);
            SetMainColor(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            _cache[key] = m;
            return m;
        }

        public static Material Transparent(Color c, float smooth = 0.85f, float metallic = 0f)
        {
            string key = $"t{c.r:0.00},{c.g:0.00},{c.b:0.00},{c.a:0.00}_{smooth:0.00}_{metallic:0.00}";
            if (_cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Lit);
            SetMainColor(m, c);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            m.SetOverrideTag("RenderType", "Transparent");
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            _cache[key] = m;
            return m;
        }

        public static Material Emissive(Color baseColor, Color emission, float intensity = 2f)
        {
            string key = $"e{baseColor.r:0.00},{baseColor.g:0.00},{baseColor.b:0.00}_{emission.r:0.00},{emission.g:0.00},{emission.b:0.00}_{intensity:0.00}";
            if (_cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Lit);
            SetMainColor(m, baseColor);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission * intensity);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.6f);
            _cache[key] = m;
            return m;
        }

        public static Material Textured(Color tint, Texture2D tex, float tiling = 1f, float smooth = 0.25f)
        {
            string key = $"x{tint.r:0.00},{tint.g:0.00},{tint.b:0.00}_{tex.GetInstanceID()}_{tiling:0.00}";
            if (_cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Lit);
            SetMainColor(m, tint);
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            _cache[key] = m;
            return m;
        }

        // ------------------------------------------------------------------
        // Procedural textures
        // ------------------------------------------------------------------
        static Texture2D _concrete, _asphalt, _belt;

        public static Texture2D Concrete()
        {
            if (_concrete != null) return _concrete;
            const int S = 512;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var rnd = new System.Random(12345);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float n = (float)rnd.NextDouble() * 0.10f;
                    float v = 0.52f + n;
                    // expansion joints every 128 px
                    bool joint = (x % 128) < 2 || (y % 128) < 2;
                    if (joint) v *= 0.72f;
                    // subtle stains
                    float sx = Mathf.PerlinNoise(x * 0.02f, y * 0.02f);
                    v += (sx - 0.5f) * 0.08f;
                    t.SetPixel(x, y, new Color(v, v, v * 0.99f, 1f));
                }
            t.Apply();
            _concrete = t;
            return t;
        }

        public static Texture2D Asphalt()
        {
            if (_asphalt != null) return _asphalt;
            const int S = 256;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            var rnd = new System.Random(999);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float n = (float)rnd.NextDouble() * 0.12f;
                    float v = 0.16f + n;
                    t.SetPixel(x, y, new Color(v, v, v + 0.01f, 1f));
                }
            t.Apply();
            _asphalt = t;
            return t;
        }

        public static Texture2D Belt()
        {
            if (_belt != null) return _belt;
            const int S = 64;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float rib = (x % 8) < 2 ? 0.22f : 0.13f;
                    t.SetPixel(x, y, new Color(rib, rib, rib + 0.01f, 1f));
                }
            t.Apply();
            _belt = t;
            return t;
        }
    }

    /// <summary>Primitive spawners used by the world builder.</summary>
    public static class Prim
    {
        public static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            if (collider) go.AddComponent<BoxCollider>();
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            if (r != null) { r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true; }
            return go;
        }

        public static GameObject BoxW(Transform parent, string name, Vector3 worldPos, Vector3 size, Material mat, bool collider = false)
        {
            var go = Box(parent, name, parent.InverseTransformPoint(worldPos), size, mat, collider);
            return go;
        }

        public static GameObject Cylinder(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider = false, int segments = 16)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            if (collider) go.AddComponent<BoxCollider>();
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        public static GameObject Sphere(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        /// <summary>Add a world-space box collider used for click raycasts.</summary>
        public static BoxCollider AddCollider(GameObject go, Vector3 center, Vector3 size)
        {
            var c = go.AddComponent<BoxCollider>();
            c.center = center;
            c.size = size;
            return c;
        }
    }
}
