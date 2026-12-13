using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace IAConector.Desktop.Controls;

public sealed class UserInteraction {

    private static readonly ConditionalWeakTable<TopLevel, UserInteraction> _byTopLevel = [];

    private readonly HashSet<Key> _keysDown = [];

    private UserInteraction(TopLevel topLevel) {
        topLevel.AddHandler(InputElement.PointerPressedEvent, (_, _) => HasInteracted = true, RoutingStrategies.Tunnel, handledEventsToo: true);
        topLevel.AddHandler(InputElement.KeyDownEvent, (_, e) => _keysDown.Add(e.Key), RoutingStrategies.Tunnel, handledEventsToo: true);
        topLevel.AddHandler(InputElement.KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    public bool HasInteracted { get; private set; }

    public static UserInteraction For(TopLevel topLevel) {
        return _byTopLevel.GetValue(topLevel, created => new UserInteraction(created));
    }

    private void OnKeyUp(object? sender, KeyEventArgs e) {
        if(_keysDown.Remove(e.Key) && e.Key != Key.Enter) {
            HasInteracted = true;
        }
    }
}
