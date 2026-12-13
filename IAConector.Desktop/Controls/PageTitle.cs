using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace IAConector.Desktop.Controls;

public static class PageTitle {

    public const string ClassName = "PageTitle";

    public static TextBlock? Find(Visual root) {
        return root.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(text => text.Classes.Contains(ClassName) && text.IsEffectivelyVisible);
    }

    public static bool FocusIn(Visual root) {
        return Find(root)?.Focus(NavigationMethod.Tab) == true;
    }
}
