FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

COPY FarmManagementSystem.csproj .
RUN dotnet restore

COPY Program.cs DataValidation.cs ./
RUN dotnet publish FarmManagementSystem.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FarmManagementSystem.dll"]