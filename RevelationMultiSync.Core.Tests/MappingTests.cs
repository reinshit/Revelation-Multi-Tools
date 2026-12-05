using RevelationMultiSync.Core.Models;
using RevelationMultiSync.Core.Services;

namespace RevelationMultiSync.Core.Tests;

// Pure bit-math from the mapping port (the parts that don't need live windows).
public class MappingTests
{
    [Theory]
    [InlineData(0.0, 100, 0)]
    [InlineData(0.5, 100, 50)]
    [InlineData(1.0, 100, 99)]    // clamped to size-1
    [InlineData(0.5, 0, 0)]       // zero-size span
    [InlineData(-1.0, 100, 0)]    // clamped to >= 0
    public void Scale_clamps_inside_span(double frac, int size, int expected)
        => Assert.Equal(expected, Mapping.Scale(frac, size));

    [Fact]
    public void MakeLparam_packs_x_low_y_high()
    {
        Assert.Equal((20 << 16) | 10, Mapping.MakeLparam(10, 20));
        Assert.Equal(0, Mapping.MakeLparam(0, 0));
    }

    [Fact]
    public void KeyLparam_keydown_has_scancode_and_repeat_bit()
    {
        var ev = new InputEvent { Kind = "key", Msg = 0x0100 /* WM_KEYDOWN */, Scan = 0x1E };
        // repeat=1 | scan<<16
        Assert.Equal(unchecked((int)0x001E0001), Mapping.KeyLparam(ev));
    }

    [Fact]
    public void KeyLparam_keyup_sets_transition_and_previous_bits()
    {
        var ev = new InputEvent { Kind = "key", Msg = 0x0101 /* WM_KEYUP */, Scan = 0x1E };
        // 0x001E0001 | (1<<30) | (1<<31)
        Assert.Equal(unchecked((int)0xC01E0001), Mapping.KeyLparam(ev));
    }

    [Fact]
    public void KeyLparam_extended_sets_bit_24()
    {
        var ev = new InputEvent { Kind = "key", Msg = 0x0100, Scan = 0x1E, Ext = true };
        Assert.Equal(unchecked((int)0x011E0001), Mapping.KeyLparam(ev));
    }
}

public class InputEventMacroTests
{
    [Fact]
    public void Macro_round_trips_with_python_compatible_keys()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"macros_{Guid.NewGuid():N}");
        try
        {
            var events = new List<InputEvent>
            {
                new() { Kind = "mouse", Msg = 0x0201, T = 0.0, Fx = 0.5, Fy = 0.25,
                        Path = new List<PathStep> { new("RenderWnd", 0) } },
                new() { Kind = "key", Msg = 0x0100, T = 0.3, Vk = 0x41, Scan = 0x1E },
            };
            string path = MacroStore.Save(folder, "test macro", events);
            Assert.True(File.Exists(path));

            string json = File.ReadAllText(path);
            Assert.Contains("\"events\"", json);
            Assert.Contains("\"fx\"", json);               // camelCase keys like the Python format
            Assert.Contains("\"RenderWnd\"", json);         // path serialized with the class name

            List<InputEvent> loaded = MacroStore.Load(path);
            Assert.Equal(2, loaded.Count);
            Assert.Equal("mouse", loaded[0].Kind);
            Assert.Equal(0.5, loaded[0].Fx);
            Assert.Single(loaded[0].Path);
            Assert.Equal("RenderWnd", loaded[0].Path[0].Cls);
            Assert.Equal(0x41u, loaded[1].Vk);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
