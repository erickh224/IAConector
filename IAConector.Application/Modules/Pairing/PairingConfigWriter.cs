using IAConector.Application.Services.Hosting;

namespace IAConector.Application.Modules.Pairing;

public interface IPairingConfigWriter {
    void AddOwner(long telegramUserId, string? displayName);

    void SetForumGroup(long chatId);
}

public sealed class PairingConfigWriter : IPairingConfigWriter {

    private readonly Lock _gate = new();
    private readonly Func<string> _path;

    public PairingConfigWriter() : this(UserConfigFile.ResolvePath) {
    }

    public PairingConfigWriter(Func<string> path) {
        _path = path;
    }

    public void AddOwner(long telegramUserId, string? displayName) {
        Update(config => UserConfigSetup.AddOwner(config, telegramUserId, displayName));
    }

    public void SetForumGroup(long chatId) {
        Update(config => UserConfigSetup.ApplyForumGroup(config, chatId));
    }

    private void Update(Action<System.Text.Json.Nodes.JsonObject> change) {
        lock(_gate) {
            var path = _path();
            var config = UserConfigFile.Load(path);
            change(config);
            UserConfigFile.Save(path, config);
        }
    }
}
