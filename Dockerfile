FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /build
COPY src/NirvanaOnline.Server.Host/ ./host/
RUN dotnet publish ./host/NirvanaOnline.Server.Host.csproj --configuration Release --output /app --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV NIRVANA_PORT=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "NirvanaOnline.Server.Host.dll"]
