# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so the layer is cached until a project file changes.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/TradeJournal.Domain/TradeJournal.Domain.csproj src/TradeJournal.Domain/
COPY src/TradeJournal.Application/TradeJournal.Application.csproj src/TradeJournal.Application/
COPY src/TradeJournal.Infrastructure/TradeJournal.Infrastructure.csproj src/TradeJournal.Infrastructure/
COPY src/TradeJournal.Web/TradeJournal.Web.csproj src/TradeJournal.Web/
RUN dotnet restore src/TradeJournal.Web/TradeJournal.Web.csproj

COPY src/ src/
# No --no-restore here: the SDK only adds the Blazor framework assets package (blazor.web.js)
# when it sees the Razor files, which the project-files-only restore above cannot.
RUN dotnet publish src/TradeJournal.Web/TradeJournal.Web.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DataProtection__KeysPath=/app/keys
# Data protection keys live in a volume so sign-in cookies survive restarts.
RUN mkdir -p /app/keys && chown "$APP_UID" /app/keys
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "TradeJournal.Web.dll"]
