// Substituts minimaux des types Unity utilisés par le dossier Core, pour lancer les tests hors de Unity (dotnet test).
// Ils reproduisent le comportement de Unity pour ce dont les règles ont besoin (vecteurs, Mathf) ;
// JsonUtility n'est pas reproduit : les tests de sauvegarde ne tournent que dans Unity.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 one => new(1, 1);
        public static Vector2 zero => new(0, 0);
        public static Vector2 up => new(0, 1);
        public static Vector2 down => new(0, -1);
        public static Vector2 right => new(1, 0);
        public static Vector2 left => new(-1, 0);
        public float magnitude => (float)System.Math.Sqrt(x * x + y * y);
        public float sqrMagnitude => x * x + y * y;
        public Vector2 normalized => magnitude > 0 ? this / magnitude : this;
        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x - b.x, a.y - b.y);
        public static Vector2 operator -(Vector2 a) => new(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, float f) => new(a.x * f, a.y * f);
        public static Vector2 operator *(float f, Vector2 a) => new(a.x * f, a.y * f);
        public static Vector2 operator /(Vector2 a, float f) => new(a.x / f, a.y / f);
        public static bool operator ==(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);
        public override bool Equals(object o) => o is Vector2 v && v == this;
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode();
    }

    public struct Vector2Int : System.IEquatable<Vector2Int>
    {
        public int x, y;
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
        public static Vector2Int operator +(Vector2Int a, Vector2Int b) => new(a.x + b.x, a.y + b.y);
        public static Vector2Int operator -(Vector2Int a, Vector2Int b) => new(a.x - b.x, a.y - b.y);
        public static bool operator ==(Vector2Int a, Vector2Int b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(Vector2Int a, Vector2Int b) => !(a == b);
        public bool Equals(Vector2Int o) => o == this;
        public override bool Equals(object o) => o is Vector2Int v && v == this;
        public override int GetHashCode() => x * 73856093 ^ y;
        public static implicit operator Vector2(Vector2Int v) => new(v.x, v.y);
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new(1, 1, 1);
        public static Color Lerp(Color a, Color b, float t) => new(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        public static Color operator *(Color c, float f) => new(c.r * f, c.g * f, c.b * f, c.a * f);
    }

    public class Texture2D
    {
        public Texture2D(int w, int h) { }
        public void SetPixel(int x, int y, Color c) { }
        public void Apply() { }
    }

    public static class Application { public static string persistentDataPath => "."; }
    public static class JsonUtility { public static string ToJson(object o) => ""; public static T FromJson<T>(string s) => default; }
    public static class Debug
    {
        public static void Log(object o) { }
        public static void LogWarning(object o) { }
    }

    public static class Mathf
    {
        public const float PI = (float)System.Math.PI;
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => Clamp(v, 0, 1);
        public static float Cos(float v) => (float)System.Math.Cos(v);
        public static float Sin(float v) => (float)System.Math.Sin(v);
        public static float Sqrt(float v) => (float)System.Math.Sqrt(v);
        public static int FloorToInt(float v) => (int)System.Math.Floor(v);
        public static int RoundToInt(float v) => (int)System.Math.Round(v, System.MidpointRounding.ToEven); // comme Unity
        public static float InverseLerp(float a, float b, float v) => a == b ? 0 : Clamp01((v - a) / (b - a));
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Max(params float[] v) { float m = v[0]; foreach (var x in v) if (x > m) m = x; return m; }
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float MoveTowards(float c, float t, float d) => System.Math.Abs(t - c) <= d ? t : c + System.Math.Sign(t - c) * d;
    }
}

