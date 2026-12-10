using Google.Apis.Auth.OAuth2;
using IAConector.Infra.GoogleChat.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.GoogleChat;

public sealed class GoogleChatTokenProvider {

    private readonly GoogleChatOptions _options;
    private GoogleCredential? _credential;

    public GoogleChatTokenProvider(IOptions<GoogleChatOptions> options) {
        _options = options.Value;
    }

    public async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default) {
        if(string.IsNullOrWhiteSpace(_options.ServiceAccountJson) && string.IsNullOrWhiteSpace(_options.ServiceAccountJsonPath)) {
            return null;
        }

        _credential ??= await CreateCredentialAsync(cancellationToken);
        return await _credential.UnderlyingCredential.GetAccessTokenForRequestAsync(cancellationToken: cancellationToken);
    }

    private async Task<GoogleCredential> CreateCredentialAsync(CancellationToken cancellationToken) {
        await Task.CompletedTask;

        GoogleCredential credential;
        if(!string.IsNullOrWhiteSpace(_options.ServiceAccountJson)) {
            credential = GoogleCredential.FromJson(_options.ServiceAccountJson)
                .CreateScoped("https://www.googleapis.com/auth/chat.bot");
        } else {
            credential = GoogleCredential.FromFile(_options.ServiceAccountJsonPath!)
                .CreateScoped("https://www.googleapis.com/auth/chat.bot");
        }

        return credential;
    }
}
