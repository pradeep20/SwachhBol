# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
# Copy csproj files first to cache NuGet restore layer

COPY ["SwachhBol.Api.csproj", "./"]
RUN dotnet restore "SwachhBol.Api.csproj"

# Copy remaining source code and publish
COPY . .
RUN dotnet publish "SwachhBol.Api.csproj" -c Release -o /app/publish

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "SwachhBol.Api.dll"]
