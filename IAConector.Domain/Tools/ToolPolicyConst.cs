namespace IAConector.Domain.Tools;

/// <summary>Qué hacer con una tool call antes de ejecutarla. Ver <c>ToolPolicyOptions</c>.</summary>
public static class ToolPolicyAction {
    public const string Allow = "allow";
    public const string Ask = "ask";
    public const string Deny = "deny";
}
