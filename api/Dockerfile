FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/FreelanceLedger.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
# Fonts for names in Indian scripts on PDFs.
RUN apt-get update && apt-get install -y --no-install-recommends fonts-noto-core && rm -rf /var/lib/apt/lists/*
COPY --from=build /app .
RUN mkdir -p data/uploads && chown $APP_UID data/uploads
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FreelanceLedger.Api.dll"]
