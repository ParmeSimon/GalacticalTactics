using UnityEngine;

namespace GalacticTactics.View
{
    /// <summary>Nébuleuse (dans le monde) + champ d'étoiles lointaines (parallaxe, suit la caméra).</summary>
    public class BackgroundView : MonoBehaviour
    {
        Camera cam;
        SpriteRenderer nebula, field;
        float nebulaAspect, fieldAspect;

        /// <summary>Images du fond, réutilisées par la vue de bataille.</summary>
        public static Sprite NebulaSprite { get; private set; }
        public static Sprite FieldSprite { get; private set; }

        public void Init(Camera camera)
        {
            cam = camera;

            var nebTex = ProceduralArt.Nebula(640, 360, 7);
            nebula = MakeLayer("Nebula", nebTex, -100);
            nebulaAspect = (float)nebTex.height / nebTex.width;

            var fieldTex = ProceduralArt.Starfield(1600, 900, 3, 2600);
            field = MakeLayer("Starfield", fieldTex, -90);
            fieldAspect = (float)fieldTex.height / fieldTex.width;
            NebulaSprite = nebula.sprite;
            FieldSprite = field.sprite;
        }

        SpriteRenderer MakeLayer(string name, Texture2D tex, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            // 1 unité de large.
            sr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            sr.sortingOrder = order;
            sr.sharedMaterial = ProceduralArt.SpriteMaterial;
            return sr;
        }

        /// <summary>Place la nébuleuse pour couvrir la zone donnée (avec de la marge).</summary>
        public void FitTo(Rect area)
        {
            // Le fondu elliptique commence à 72 % du rayon : on agrandit pour que la zone jouable reste colorée.
            float w = Mathf.Max(area.width, area.height / nebulaAspect) * 2.2f;
            nebula.transform.position = new Vector3(area.center.x, area.center.y, 0);
            nebula.transform.localScale = new Vector3(w, w, 1);
        }

        /// <summary>Teinte de la nébuleuse (cosmétique du hub) ; null = couleurs d'origine.</summary>
        public void SetNebulaTint(Color? tint) =>
            nebula.color = tint.HasValue ? Color.Lerp(Color.white, tint.Value * 1.4f, 0.75f) : Color.white;

        void LateUpdate()
        {
            if (cam == null) return;
            var p = cam.transform.position;
            field.transform.position = new Vector3(p.x, p.y, 0);
            float viewH = cam.orthographicSize * 2f, viewW = viewH * cam.aspect;
            float w = Mathf.Max(viewW, viewH / fieldAspect) * 1.05f;
            field.transform.localScale = new Vector3(w, w, 1);
        }
    }
}
