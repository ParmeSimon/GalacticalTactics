using UnityEngine;

namespace GalacticTactics.View
{
    /// <summary>
    /// Flèche de trajet d'une flotte, du nez du vaisseau jusqu'à sa destination (dessin : shader RouteArrow).
    /// Toujours plus petite que le vaisseau, quel que soit le zoom.
    /// </summary>
    public class RouteArrow : MonoBehaviour
    {
        const float Margin = 0.8f;       // même valeur que MARGIN dans le shader
        // Demi-largeur de la pointe (sa longueur : 2,7 fois plus).
        const float ShipShare = 0.17f;   // en part de la longueur du vaisseau : pointe deux fois plus courte que lui
        const float ScreenMax = 0.024f;  // en part de la demi-hauteur visible : reste fine de près
        const float ScreenMin = 0.006f;  // carte entière : encore visible
        const float MinLength = 2.7f;    // plus court que la pointe : rien (le vaisseau arrive)

        static readonly int LengthId = Shader.PropertyToID("_Length"), ColorId = Shader.PropertyToID("_Color");
        static Material material;
        static Mesh quad;

        MeshRenderer view;
        MaterialPropertyBlock block;
        Color color;

        public static RouteArrow Create(Transform parent, Color color, int sortingOrder)
        {
            if (material == null) material = new Material(Resources.Load<Shader>("Shaders/RouteArrow"));
            if (quad == null)
            {
                quad = new Mesh { name = "RouteArrow" };
                quad.vertices = new[] { new Vector3(0, -0.5f), new Vector3(1, -0.5f), new Vector3(0, 0.5f), new Vector3(1, 0.5f) };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                quad.RecalculateBounds();
            }
            var go = new GameObject("Route");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var arrow = go.AddComponent<RouteArrow>();
            arrow.view = go.AddComponent<MeshRenderer>();
            arrow.view.sharedMaterial = material;
            arrow.view.sortingOrder = sortingOrder;
            arrow.view.enabled = false;
            arrow.block = new MaterialPropertyBlock();
            arrow.color = color;
            return arrow;
        }

        public void Hide() => view.enabled = false;

        /// <summary>Trace la flèche de from à to ; shipSize : longueur du vaisseau affiché ; endGap : distance laissée libre à l'arrivée.</summary>
        public void Show(Vector2 from, Vector2 to, float shipSize, float endGap, float orthographicSize)
        {
            float half = Mathf.Max(Mathf.Min(shipSize * ShipShare, orthographicSize * ScreenMax), orthographicSize * ScreenMin);
            float startGap = shipSize * 0.6f; // juste devant le nez
            var way = to - from;
            float distance = way.magnitude;
            float length = (distance - startGap - endGap) / half; // en demi-largeurs
            view.enabled = length > MinLength;
            if (!view.enabled) return;

            var dir = way / distance;
            var start = from + dir * (startGap - Margin * half);
            var t = transform;
            t.position = new Vector3(start.x, start.y, 0);
            t.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            t.localScale = new Vector3((length + 2f * Margin) * half, 2f * (1f + Margin) * half, 1);

            block.SetColor(ColorId, color);
            block.SetFloat(LengthId, length);
            view.SetPropertyBlock(block);
        }
    }
}
