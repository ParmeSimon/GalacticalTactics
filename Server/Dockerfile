# Serveur des parties en ligne. À construire depuis la racine du dépôt (il compile aussi Assets/Scripts/Core) :
#   docker build -f Server/Dockerfile -t galactical-server .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY Assets/Scripts/Core Assets/Scripts/Core
COPY Assets/Scripts/ThirdParty Assets/Scripts/ThirdParty
COPY Tools/tests/UnityStubs.cs Tools/tests/UnityStubs.cs
COPY Server/src Server/src
RUN dotnet publish Server/src/GalacticTactics.Server.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Le serveur ne tourne pas en root : le compte « app » de l'image (APP_UID) ne peut écrire que dans /data.
RUN mkdir -p /data && chown "$APP_UID" /data && chmod 700 /data
ENV PORT=8080 GT_DB=/data/galactical.db DOTNET_CLI_TELEMETRY_OPTOUT=1
VOLUME /data
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "GalacticTactics.Server.dll"]
