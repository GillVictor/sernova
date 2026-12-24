# API image (lot 9, D81). Build context: the repository root, because the reference data
# (docs/reference/seed) and the error codes (docs/reference/error-codes.json) are embedded in the build.
#   docker build -f backend/Dockerfile -t servnova-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY docs/reference/seed docs/reference/seed
COPY docs/reference/error-codes.json docs/reference/
COPY backend/Directory.Build.props backend/Directory.Packages.props backend/.editorconfig backend/
COPY backend/src backend/src
RUN dotnet publish backend/src/ServNova.Api/ServNova.Api.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Uploaded files (justificatifs, photos, pieces of a dispute) live in a volume, outside the image.
RUN mkdir -p /data/files && chown "$APP_UID" /data/files
ENV ASPNETCORE_URLS=http://+:8080 \
    Files__Root=/data/files
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ServNova.Api.dll"]
