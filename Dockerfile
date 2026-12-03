# The whole app in one container (web pages and API on one address), for hosts such as Render.
# docker-compose.yml builds the two parts separately instead and does not use this file.
FROM node:24-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ .
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY api/ .
RUN dotnet publish src/FreelanceLedger.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
# Fonts for names in Indian scripts on PDFs.
RUN apt-get update && apt-get install -y --no-install-recommends fonts-noto-core && rm -rf /var/lib/apt/lists/*
COPY --from=api /app .
COPY --from=web /web/dist/freelanceledger-web/browser ./wwwroot
RUN mkdir -p data/uploads && chown $APP_UID data/uploads
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FreelanceLedger.Api.dll"]
