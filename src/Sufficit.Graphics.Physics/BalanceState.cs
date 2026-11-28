using System.Numerics;

namespace Sufficit.Graphics.Physics;

/// <summary>Balance state reported by <see cref="BalanceController"/>.</summary>
public enum BalanceState
{
    /// <summary>Negligible sway.</summary>
    Stable,
    /// <summary>Visible sway, recoverable in place.</summary>
    Swaying,
    /// <summary>Capture point beyond the base of support; a recovery step is needed.</summary>
    Stumbling,
    /// <summary>Unrecoverable; the character is falling or down.</summary>
    Fallen
}
