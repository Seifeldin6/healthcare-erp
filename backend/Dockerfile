# Stage 1: Build & Publish
FROM mcr.microsoft.com/dotnet/sdk:9.0-alpine AS build
WORKDIR /app

COPY src/Erp.slnx ./src/
COPY src/Erp.Api/Erp.Api.csproj ./src/Erp.Api/
COPY src/Erp.MediaWorker/Erp.MediaWorker.csproj ./src/Erp.MediaWorker/
COPY src/Erp.SharedKernel/Erp.SharedKernel.csproj ./src/Erp.SharedKernel/
COPY src/Modules/Erp.Modules.Core/Erp.Modules.Core.csproj ./src/Modules/Erp.Modules.Core/
COPY src/Modules/Erp.Modules.Consultations/Erp.Modules.Consultations.csproj ./src/Modules/Erp.Modules.Consultations/
COPY src/Modules/Erp.Modules.HospitalBookings/Erp.Modules.HospitalBookings.csproj ./src/Modules/Erp.Modules.HospitalBookings/
COPY src/Modules/Erp.Modules.Accounting/Erp.Modules.Accounting.csproj ./src/Modules/Erp.Modules.Accounting/
COPY src/Modules/Erp.Modules.Inpatient/Erp.Modules.Inpatient.csproj ./src/Modules/Erp.Modules.Inpatient/
COPY tests/Erp.Tests/Erp.Tests.csproj ./tests/Erp.Tests/

RUN dotnet restore src/Erp.slnx

COPY src/ ./src/

RUN dotnet publish src/Erp.Api/Erp.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# Stage 2: Minimal Alpine Runtime
FROM mcr.microsoft.com/dotnet/aspnet:9.0-alpine AS runtime
WORKDIR /app

RUN apk add --no-cache curl tzdata \
    && addgroup -S appgroup \
    && adduser -S appuser -G appgroup \
    && mkdir -p /app/App_Data/uploads \
    && chown -R appuser:appgroup /app/App_Data

USER appuser

COPY --from=build --chown=appuser:appgroup /app/publish .

ENV ASPNETCORE_URLS=http://+:5000 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    FileStorage__RootPath=/app/App_Data/uploads

EXPOSE 5000

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
  CMD curl -fsS http://localhost:5000/health || exit 1

ENTRYPOINT ["dotnet", "Erp.Api.dll"]
