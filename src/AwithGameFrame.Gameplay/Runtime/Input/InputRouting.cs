namespace AwithGameFrame.Gameplay.Input
{
    /// <summary>Runs before gameplay publication. Return true to consume the action; callbacks run on the input thread.</summary>
    public interface IInputRouter
    {
        /// <summary>Routes an input action event and returns true if the event was consumed.</summary>
        bool Route(InputActionEvent input);
    }

    /// <summary>Represents an immutable snapshot of a single input action binding.</summary>
    public sealed class InputBindingSnapshot
    {
        /// <summary>Initializes an input binding snapshot.</summary>
        public InputBindingSnapshot(string contextId, string action, string control, float scale = 1, float deadZone = 0.1f)
        {
            ContextId = contextId; Action = action; Control = control; Scale = scale; DeadZone = deadZone;
        }
        /// <summary>Gets the owning input context identifier.</summary>
        public string ContextId { get; }
        /// <summary>Gets the logical action name.</summary>
        public string Action { get; }
        /// <summary>Gets the bound control identifier.</summary>
        public string Control { get; }
        /// <summary>Gets the axis scale multiplier.</summary>
        public float Scale { get; }
        /// <summary>Gets the control dead-zone threshold.</summary>
        public float DeadZone { get; }
    }
}
