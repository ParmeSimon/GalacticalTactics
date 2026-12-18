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
ENV PORT=8080 GT_DB=/data/galactical.db
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "GalacticTactics.Server.dll"]
