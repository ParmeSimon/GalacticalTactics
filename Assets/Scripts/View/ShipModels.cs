using System.Collections.Generic;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticTactics.View
{
    /// <summary>
    /// Modèles 3D des vaisseaux (Resources/Models/Vaisseaux, exportés par Tools/art/blender_ships_export.py) :
    /// « vaisseau_&lt;type&gt; » pour la fenêtre de flotte, « marqueur_vaisseau » / « marqueur_chasseur » pour la carte.
    /// Dans le modèle, l'avant est +Z et le haut +Y.
    /// </summary>
    public static class ShipModels
    {
        public const string Folder = "Models/Vaisseaux/";
        public const string MarkerShip = "marqueur_vaisseau";
        public const string MarkerFighter = "marqueur_chasseur";

        static readonly Dictionary<string, GameObject> prefabs = new();
        static readonly Dictionary<string, Material> materials = new();
        static Shader shader;

        /// <summary>Charge un modèle en arrière-plan : le premier affichage ne fige plus l'image.</summary>
        public static System.Collections.IEnumerator Preload(string name)
        {
            if (prefabs.ContainsKey(name)) yield break;
            var request = Resources.LoadAsync<GameObject>(Folder + name);
            yield return request;
            prefabs[name] = request.asset as GameObject;
        }

        public static GameObject Prefab(string name)
        {
            if (!prefabs.TryGetValue(name, out var p))
            {
                p = Resources.Load<GameObject>(Folder + name);
                prefabs[name] = p;
            }
            return p;
        }

        /// <summary>
        /// Instancie un modèle sous parent : centré sur l'origine du parent, sa plus grande dimension ramenée à size.
        /// tint : teinte de la coque (marqueurs de la carte, couleur de l'empire) ; null = couleurs du modèle.
        /// skin : skin de vaisseau du joueur (coque, pièces sombres et lumières recolorées) ; ignoré si tint est donné.
        /// Renvoie null si le modèle n'existe pas (pas encore exporté).
        /// </summary>
        public static GameObject Spawn(string name, Transform parent, float size, Color? tint = null, int layer = -1, int sortingOrder = 0,
            CosmeticDef skin = null)
        {
            var prefab = Prefab(name);
            if (prefab == null) return null;
            var model = Object.Instantiate(prefab);
            model.name = name;
            model.transform.position = Vector3.zero;

            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) { Object.Destroy(model); return null; }
            var bounds = renderers[0].bounds;
            foreach (var r in renderers)
            {
                bounds.Encapsulate(r.bounds);
                var src = r.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++) dst[i] = Convert(src[i], tint, tint.HasValue ? null : skin);
                r.sharedMaterials = dst;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.sortingOrder = sortingOrder;
            }
            float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            float k = longest > 1e-5f ? size / longest : 1f;
            model.transform.localScale *= k;
            model.transform.position = -bounds.center * k;
            model.transform.SetParent(parent, false);
            if (layer >= 0)
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return model;
        }

        /// <summary>Matériau importé de Blender → matériau Ship3D (partagé). Feux, réacteurs et hublots restent lumineux.</summary>
        static Material Convert(Material src, Color? tint, CosmeticDef skin)
        {
            string n = src != null ? src.name.ToLowerInvariant() : "";
            string key = n + "|" + (tint.HasValue ? ColorUtility.ToHtmlStringRGB(tint.Value) : "-") + "|" + skin?.Id;
            if (materials.TryGetValue(key, out var m)) return m;

            if (shader == null) shader = Shader.Find("GalacticTactics/Ship3D");
            var col = src != null && src.HasProperty("_Color") ? src.color : new Color(0.62f, 0.64f, 0.68f);
            float emit = n.Contains("feu") || n.Contains("reacteur") || n.Contains("ecran") ? 1f : n.Contains("hublot") ? 0.7f : 0f;
            if (n.Contains("reacteur")) col = new Color(0.55f, 0.8f, 1f);
            if (n.Contains("verriere")) col = new Color(0.1f, 0.15f, 0.22f);
            float lum = Mathf.Clamp01(col.r * 0.3f + col.g * 0.59f + col.b * 0.11f);
            if (tint.HasValue && emit == 0f)
            {
                // Marqueur : la couleur de l'empire, modulée par la clarté d'origine (coque claire, pièces sombres).
                col = tint.Value * (0.45f + 0.75f * lum);
            }
            else if (skin != null)
            {
                // Skin : coque claire à la couleur principale, pièces sombres et lumières à la couleur secondaire.
                col = emit > 0f ? Color.Lerp(col, skin.Secondary, 0.7f)
                    : Color.Lerp(skin.Secondary * 0.55f, skin.Primary, Mathf.SmoothStep(0.15f, 0.7f, lum));
            }
            col.a = 1f;
            m = new Material(shader) { name = "Ship3D " + n };
            m.color = col;
            m.SetFloat("_Emission", emit);
            materials[key] = m;
            return m;
        }
    }
}
