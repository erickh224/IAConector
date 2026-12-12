# syntax=docker/dockerfile:1
# IAConector — imagen del bot, un Worker Service (solo chat: sin Claude Code ni herdr, ver docs/DOCKER.md)
# Build: docker build -t iaconector:latest .
# Run:   docker run -p 8080:8080 -v iaconector-data:/data iaconector:latest

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["IAConector.sln", "Directory.Build.props", "global.json", "./"]
COPY ["IAConector.Worker/IAConector.Worker.csproj", "IAConector.Worker/"]
COPY ["IAConector.Application/IAConector.Application.csproj", "IAConector.Application/"]
COPY ["IAConector.Domain/IAConector.Domain.csproj", "IAConector.Domain/"]
COPY ["IAConector.Abstractions/IAConector.Abstractions.csproj", "IAConector.Abstractions/"]
COPY ["IAConector.Infra.Anthropic/IAConector.Infra.Anthropic.csproj", "IAConector.Infra.Anthropic/"]
COPY ["IAConector.Infra.ClaudeCode/IAConector.Infra.ClaudeCode.csproj", "IAConector.Infra.ClaudeCode/"]
COPY ["IAConector.Infra.Documents/IAConector.Infra.Documents.csproj", "IAConector.Infra.Documents/"]
COPY ["IAConector.Infra.EntityFramework/IAConector.Infra.EntityFramework.csproj", "IAConector.Infra.EntityFramework/"]
COPY ["IAConector.Infra.GoogleChat/IAConector.Infra.GoogleChat.csproj", "IAConector.Infra.GoogleChat/"]
COPY ["IAConector.Infra.Herdr/IAConector.Infra.Herdr.csproj", "IAConector.Infra.Herdr/"]
COPY ["IAConector.Infra.LocalControl/IAConector.Infra.LocalControl.csproj", "IAConector.Infra.LocalControl/"]
COPY ["IAConector.Infra.Mcp/IAConector.Infra.Mcp.csproj", "IAConector.Infra.Mcp/"]
COPY ["IAConector.Infra.OpenAi/IAConector.Infra.OpenAi.csproj", "IAConector.Infra.OpenAi/"]
COPY ["IAConector.Infra.Telegram/IAConector.Infra.Telegram.csproj", "IAConector.Infra.Telegram/"]
COPY ["IAConector.Infra.WhatsApp/IAConector.Infra.WhatsApp.csproj", "IAConector.Infra.WhatsApp/"]

RUN dotnet restore "IAConector.Worker/IAConector.Worker.csproj"

COPY . .
WORKDIR "/src/IAConector.Worker"
RUN dotnet build "IAConector.Worker.csproj" -c $BUILD_CONFIGURATION -o /app/build --no-restore

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "IAConector.Worker.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    /p:UseAppHost=false \
    --no-restore

FROM base AS final
ARG APP_VERSION=1.0.0
LABEL org.opencontainers.image.title="IAConector" \
      org.opencontainers.image.version="${APP_VERSION}" \
      org.opencontainers.image.description="IAConector: puente entre chats y Claude (.NET 10)"

WORKDIR /app
COPY --from=publish /app/publish .

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /data \
    && chown -R $APP_UID /data

USER $APP_UID

ENV DOTNET_ENVIRONMENT=Production \
    Http__BindAddress=0.0.0.0 \
    Http__Port=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    Database__Path=/data/iaconector.db \
    ElasticApm__Enabled=false


ENTRYPOINT ["dotnet", "iaconector.dll"]
