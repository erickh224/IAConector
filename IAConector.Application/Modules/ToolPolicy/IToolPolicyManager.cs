namespace IAConector.Application.Modules.ToolPolicy;

public interface IToolPolicyManager {
    /// <summary>Devuelve <c>allow</c>, <c>ask</c> o <c>deny</c> para el nombre de tool dado.</summary>
    string Evaluate(string toolName);
}
