# ---- Angular client ----
FROM node:22-alpine AS client
WORKDIR /app/client
COPY client/package.json client/package-lock.json ./
RUN npm ci
COPY client/ ./
# The Angular build writes into ../src/Calibra.Web/wwwroot
RUN npx ng build

# ---- .NET API ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Calibra.sln ./
COPY src/ src/
COPY tests/ tests/
COPY --from=client /app/src/Calibra.Web/wwwroot src/Calibra.Web/wwwroot
RUN dotnet test tests/Calibra.Core.Tests -c Release
RUN dotnet publish src/Calibra.Web -c Release -o /out

# ---- Runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out ./
# Mount a volume at /data so the SQLite database and data-protection keys survive restarts.
ENV ASPNETCORE_URLS=http://+:8080 \
    ConnectionStrings__Default="Data Source=/data/calibra.db" \
    DataProtection__KeysPath=/data/keys
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "Calibra.Web.dll"]
