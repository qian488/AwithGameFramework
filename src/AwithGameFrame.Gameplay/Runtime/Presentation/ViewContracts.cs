using System;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Resources;

namespace AwithGameFrame.Extensions.Presentation
{
    /// <summary>Describes a request to open a view with presentation layer, modality, and focus options.</summary>
    public sealed class ViewRequest
    {
        /// <summary>Initializes a view presentation request.</summary>
        public ViewRequest(string key, int layer = 0, bool modal = false, bool takesFocus = true)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("View key cannot be empty.", nameof(key));
            Key = key; Layer = layer; Modal = modal; TakesFocus = takesFocus;
        }
        /// <summary>Gets the view asset or registration key.</summary>
        public string Key { get; }
        /// <summary>Gets the presentation layer used for ordering views.</summary>
        public int Layer { get; }
        /// <summary>Gets a value indicating whether this view covers lower views and blocks input beneath it.</summary>
        public bool Modal { get; }
        /// <summary>Gets a value indicating whether this view can receive focus.</summary>
        public bool TakesFocus { get; }
    }

    /// <summary>Represents a logical input action routed to open views.</summary>
    public readonly struct ViewInput
    {
        /// <summary>Initializes a view input message with an action name and optional payload.</summary>
        public ViewInput(string action, object payload = null)
        {
            if (string.IsNullOrWhiteSpace(action)) throw new ArgumentException("Input action cannot be empty.", nameof(action));
            Action = action; Payload = payload;
        }
        /// <summary>Gets the logical action name.</summary>
        public string Action { get; }
        /// <summary>Gets the optional payload associated with the action.</summary>
        public object Payload { get; }
    }

    /// <summary>Represents the computed ordering, coverage, input availability, and focus state of a view.</summary>
    public readonly struct ViewState
    {
        /// <summary>Initializes a computed view presentation state.</summary>
        public ViewState(int order, bool covered, bool inputEnabled, bool focused)
        { Order = order; IsCovered = covered; IsInputEnabled = inputEnabled; IsFocused = focused; }
        /// <summary>Gets the zero-based z-order index from lowest to highest.</summary>
        public int Order { get; }
        /// <summary>Gets a value indicating whether a higher modal view covers this view.</summary>
        public bool IsCovered { get; }
        /// <summary>Gets a value indicating whether this view is eligible to receive routed input.</summary>
        public bool IsInputEnabled { get; }
        /// <summary>Gets a value indicating whether this view currently holds focus.</summary>
        public bool IsFocused { get; }
    }

    /// <summary>Represents a host-implemented UI view managed by <see cref="ViewService"/>.</summary>
    public interface IView : IAsyncDisposable
    {
        /// <summary>Shows the view before it becomes active in the layout.</summary>
        Task ShowAsync(CancellationToken cancellationToken);
        /// <summary>Hides the view during closing or rollback cleanup.</summary>
        Task HideAsync(CancellationToken cancellationToken);
        /// <summary>Applies the computed ordering, coverage, input, and focus state to the view.</summary>
        void ApplyState(ViewState state);
        /// <summary>Handles a routed view input action and returns true if the action was consumed.</summary>
        bool HandleInput(ViewInput input);
    }

    /// <summary>Creates <see cref="IView"/> instances for presentation requests.</summary>
    public interface IViewFactory
    {
        /// <summary>Return every created view, including late success after cancellation, so the service can release it. The resource scope is borrowed; only the service disposes it.</summary>
        Task<IView> CreateAsync(ViewRequest request, ResourceScope resources, CancellationToken cancellationToken);
    }

    /// <summary>Represents a handle to an open view managed by <see cref="ViewService"/>.</summary>
    public sealed class ViewHandle : IAsyncDisposable
    {
        private readonly ViewService owner;
        internal ViewHandle(ViewService owner, long id, ViewRequest request, IView view, ResourceScope resources)
        { this.owner = owner; InstanceId = id; Request = request; View = view; Resources = resources; }
        /// <summary>Gets the monotonic instance identifier assigned by the view service.</summary>
        public long InstanceId { get; }
        /// <summary>Gets the request used to open this view.</summary>
        public ViewRequest Request { get; }
        internal IView View { get; }
        internal ResourceScope Resources { get; }
        /// <summary>Gets a value indicating whether this view is currently open.</summary>
        public bool IsOpen => owner.Contains(this);
        /// <summary>Gets a value indicating whether this view currently holds focus.</summary>
        public bool IsFocused => ReferenceEquals(owner.Focused, this);
        /// <summary>Closes this view and releases its owned resources.</summary>
        public Task CloseAsync() => owner.CloseAsync(this);
        /// <summary>Closes and disposes this view handle.</summary>
        public ValueTask DisposeAsync() => new ValueTask(CloseAsync());
    }
}
