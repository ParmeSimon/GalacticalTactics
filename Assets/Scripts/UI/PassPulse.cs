using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>Halo qui pulse doucement autour d'une récompense à récupérer.</summary>
    public class PassPulse : MonoBehaviour
    {
        Image image;
        Color baseColor;

        void Start()
        {
            image = GetComponent<Image>();
            baseColor = image.color;
        }

        void Update()
        {
            float k = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 3f);
            image.color = new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * k);
            transform.localScale = Vector3.one * (1f + 0.04f * k);
        }
    }
}
