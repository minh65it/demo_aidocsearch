FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["AiDocSearch.Web/AiDocSearch.Web/AiDocSearch.Web.csproj","AiDocSearch.Web/AiDocSearch.Web/"]
COPY ["AiDocSearch.Web/AiDocSearch.Web.Client/AiDocSearch.Web.Client.csproj","AiDocSearch.Web/AiDocSearch.Web.Client/"]
COPY ["AiDocSearch.ServiceDefaults/AiDocSearch.ServiceDefaults.csproj","AiDocSearch.ServiceDefaults/"]
RUN dotnet restore "./AiDocSearch.Web/AiDocSearch.Web/AiDocSearch.Web.csproj"
COPY . .
WORKDIR "/src/AiDocSearch.Web/AiDocSearch.Web"
RUN dotnet build "./AiDocSearch.Web.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./AiDocSearch.Web.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "AiDocSearch.Web.dll"]
