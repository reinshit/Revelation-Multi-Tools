using System.Text.Json.Serialization;

namespace RevelationMultiSync.Core.Models;

/// <summary>One step in a child-window path: a class name + index among same-class siblings.
/// Serialized as a 2-element array <c>["ClassName", index]</c> to match the Python macro format.</summary>
[JsonConverter(typeof(PathStepConverter))]
public readonly record struct PathStep(string Cls, int Index);

/// <summary>One normalised input event; also the macro file record format (port of mapping.InputEvent).</summary>
public sealed class InputEvent
{
    public string Kind { get; set; } = "mouse";   // "mouse" or "key"
    public uint Msg { get; set; }
    public double T { get; set; }                  // seconds since the start of a recording
    public List<PathStep> Path { get; set; } = new();
    public double Fx { get; set; }                 // position inside the child at Path (0..1)
    public double Fy { get; set; }
    public double Tfx { get; set; }                // position inside the top window's client area
    public double Tfy { get; set; }
    public uint Mk { get; set; }                   // MK_* button / modifier flags
    public int Wheel { get; set; }
    public uint Vk { get; set; }
    public uint Scan { get; set; }
    public bool Ext { get; set; }
    public bool Alt { get; set; }

    [JsonIgnore]
    public string Name => MessageNames.Of(Msg);

    public InputEvent Clone() => new()
    {
        Kind = Kind, Msg = Msg, T = T, Path = new List<PathStep>(Path),
        Fx = Fx, Fy = Fy, Tfx = Tfx, Tfy = Tfy, Mk = Mk, Wheel = Wheel,
        Vk = Vk, Scan = Scan, Ext = Ext, Alt = Alt,
    };
}

/// <summary>Display names for the window messages (port of win32.MESSAGE_NAMES).</summary>
public static class MessageNames
{
    private static readonly Dictionary<uint, string> Map = new()
    {
        [0x0200] = "MOUSE MOVE",
        [0x0201] = "LEFT MOUSE DOWN",
        [0x0202] = "LEFT MOUSE UP",
        [0x0204] = "RIGHT MOUSE DOWN",
        [0x0205] = "RIGHT MOUSE UP",
        [0x0207] = "MIDDLE MOUSE DOWN",
        [0x0208] = "MIDDLE MOUSE UP",
        [0x020A] = "MOUSE WHEEL",
        [0x0100] = "KEY DOWN",
        [0x0101] = "KEY UP",
        [0x0104] = "KEY DOWN",
        [0x0105] = "KEY UP",
        [0x0102] = "SEND CHAR",
    };

    public static string Of(uint msg) => Map.TryGetValue(msg, out string? n) ? n : "0x" + msg.ToString("X");
}

internal sealed class PathStepConverter : JsonConverter<PathStep>
{
    public override PathStep Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options)
    {
        if (reader.TokenType != System.Text.Json.JsonTokenType.StartArray)
            throw new System.Text.Json.JsonException("PathStep expects an array");
        reader.Read();
        string cls = reader.GetString() ?? "";
        reader.Read();
        int index = reader.GetInt32();
        reader.Read(); // EndArray
        return new PathStep(cls, index);
    }

    public override void Write(System.Text.Json.Utf8JsonWriter writer, PathStep value, System.Text.Json.JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteStringValue(value.Cls);
        writer.WriteNumberValue(value.Index);
        writer.WriteEndArray();
    }
}
