using System;

namespace BattleForYourSoul.Superpowers
{
    /// <summary>
    /// The two attack intents a superpower understands. Implemented by the input-acquisition component
    /// so gameplay code never touches devices, keys or the Input System directly.
    /// </summary>
    public interface ISuperpowerActions
    {
        event Action PrimaryPressed;
        event Action PrimaryReleased;
        event Action SecondaryPressed;

        /// <summary>True while the primary button is down. Used by Mind Pierce's hold-to-charge.</summary>
        bool IsPrimaryHeld { get; }
    }
}
