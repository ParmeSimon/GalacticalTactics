using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace GalacticTactics.Server;

/// <summary>
/// JSON lisible par JsonUtility (Unity) : seulement les champs publics, comme lui. Pas de propriétés
/// (GameState.Player, EmpireData.Display…), pas de champs [NonSerialized], pas de dictionnaires,
/// énumérations en nombres, noms tels quels.
/// </summary>
public static class Json
{
    public static readonly JsonSerializerOptions Options = Create();

    static JsonSerializerOptions Create()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(FieldsOnly);
        return new JsonSerializerOptions
        {
            IncludeFields = true,
            TypeInfoResolver = resolver,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            PropertyNameCaseInsensitive = false,
        };
    }

    static void FieldsOnly(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object) return;
        for (int i = info.Properties.Count - 1; i >= 0; i--)
        {
            var member = info.Properties[i].AttributeProvider as MemberInfo;
            bool keep = member is FieldInfo f && f.IsPublic && !f.IsStatic && !f.IsNotSerialized && !f.IsInitOnly && Unity(f.FieldType);
            if (!keep) info.Properties.RemoveAt(i);
        }
    }

    /// <summary>Types que JsonUtility enregistre : nombres, textes, énumérations, structures et classes [Serializable], listes et tableaux de ceux-ci.</summary>
    static bool Unity(Type t)
    {
        if (t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal)) return true;
        if (t.IsArray) return t.GetArrayRank() == 1 && Unity(t.GetElementType());
        if (t.IsGenericType)
            return t.GetGenericTypeDefinition() == typeof(List<>) && Unity(t.GetGenericArguments()[0]);
        if (t.IsValueType) return true; // Vector2, Color… (structures des substituts Unity)
        return t.IsClass && !t.IsAbstract && t.IsDefined(typeof(SerializableAttribute), false);
    }

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);

    public static byte[] Pack<T>(T value)
    {
        var raw = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        using var output = new MemoryStream();
        using (var gz = new GZipStream(output, CompressionLevel.Fastest)) gz.Write(raw, 0, raw.Length);
        return output.ToArray();
    }

    public static T Unpack<T>(byte[] data)
    {
        using var input = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return JsonSerializer.Deserialize<T>(output.ToArray(), Options);
    }

    public static string Utf8(byte[] b) => Encoding.UTF8.GetString(b);
}
