namespace RevelationMultiSync.Core.Models;

/// <summary>The per-instance control state litebox.dll polls (see lite_mod/litebox.c).</summary>
public sealed class LiteControl
{
    public bool Render { get; set; } = true;   // false = world render off (GPU ~0)
    public bool Lite { get; set; } = true;      // true = quality clamped low
    public int Fps { get; set; } = 30;          // frame cap while lite
    public double ResScale { get; set; } = 1.0; // 0.1..1.0 dynamic resolution (<1.0 = lower)
    public int FarClip { get; set; } = 0;       // render distance in metres (0 = off)
    public int TexBudget { get; set; } = 0;     // texture streaming RAM cap in MB (0 = off = no cap)
}
