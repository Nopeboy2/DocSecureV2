# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["DocSecureV2.API/DocSecureV2.API.csproj", "DocSecureV2.API/"]
COPY ["DocSecureV2.Application/DocSecureV2.Application.csproj", "DocSecureV2.Application/"]
COPY ["DocSecureV2.Domain/DocSecureV2.Domain.csproj", "DocSecureV2.Domain/"]
COPY ["DocSecureV2.Infrastructure/DocSecureV2.Infrastructure.csproj", "DocSecureV2.Infrastructure/"]
RUN dotnet restore "./DocSecureV2.API/DocSecureV2.API.csproj"
COPY . .
WORKDIR "/src/DocSecureV2.API"
RUN dotnet build "./DocSecureV2.API.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./DocSecureV2.API.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "DocSecureV2.API.dll"]