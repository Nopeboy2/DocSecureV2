FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY DocSecureV2.sln .
COPY DocSecureV2.API/DocSecureV2.API.csproj DocSecureV2.API/
COPY DocSecureV2.Application/DocSecureV2.Application.csproj DocSecureV2.Application/
COPY DocSecureV2.Domain/DocSecureV2.Domain.csproj DocSecureV2.Domain/
COPY DocSecureV2.Infrastructure/DocSecureV2.Infrastructure.csproj DocSecureV2.Infrastructure/
COPY DocSecureV2.Tests/DocSecureV2.Tests.csproj DocSecureV2.Tests/
RUN dotnet restore DocSecureV2.API/DocSecureV2.API.csproj

COPY . .
RUN dotnet publish DocSecureV2.API/DocSecureV2.API.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV PORT=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "DocSecureV2.API.dll"]
