FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build

ARG SERVICE_PROJECT
WORKDIR /src
COPY Core/Core.csproj Core/
COPY ${SERVICE_PROJECT}/${SERVICE_PROJECT}.csproj ${SERVICE_PROJECT}/
RUN dotnet restore "${SERVICE_PROJECT}/${SERVICE_PROJECT}.csproj"
COPY . .
RUN dotnet publish "${SERVICE_PROJECT}/${SERVICE_PROJECT}.csproj" \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0-noble AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet"]
