# CppPilot Cloud service image. Build from the server folder:
#   docker build -t cpppilot-cloud .
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY CppPilot.Cloud/CppPilot.Cloud.csproj CppPilot.Cloud/
RUN dotnet restore CppPilot.Cloud/CppPilot.Cloud.csproj
COPY CppPilot.Cloud/ CppPilot.Cloud/
RUN dotnet publish CppPilot.Cloud/CppPilot.Cloud.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_ENVIRONMENT=Production
# The hosting platform gives the port in PORT (Render: 10000); 8080 otherwise.
ENTRYPOINT ["sh", "-c", "exec dotnet CppPilot.Cloud.dll --urls http://0.0.0.0:${PORT:-8080}"]
