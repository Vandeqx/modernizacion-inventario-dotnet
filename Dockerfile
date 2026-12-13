FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Inventario.Api/Inventario.Api.csproj src/Inventario.Api/
RUN dotnet restore src/Inventario.Api/Inventario.Api.csproj
COPY src/Inventario.Api/ src/Inventario.Api/
RUN dotnet publish src/Inventario.Api/Inventario.Api.csproj -c Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Inventario.Api.dll"]
