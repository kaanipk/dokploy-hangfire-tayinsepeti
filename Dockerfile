FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY NuGet.Config global.json TayinSepeti.Hangfire.csproj ./
RUN dotnet restore TayinSepeti.Hangfire.csproj

COPY . .
RUN dotnet publish TayinSepeti.Hangfire.csproj \
    -c Release \
    --no-restore \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

USER root
RUN mkdir -p /app/keys && chown -R app:app /app/keys
USER app

ENV ASPNETCORE_URLS=http://+:3000 \
    ASPNETCORE_ENVIRONMENT=Production

EXPOSE 3000

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "TayinSepeti.Hangfire.dll"]
