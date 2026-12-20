FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy csproj files and restore
COPY CodeLearn.sln ./
COPY CodeLearn.Api/CodeLearn.Api.csproj CodeLearn.Api/
COPY CodeLearn.Shared/CodeLearn.Shared.csproj CodeLearn.Shared/
COPY CodeLearn.Identity/CodeLearn.Identity.csproj CodeLearn.Identity/
COPY CodeLearn.Learning/CodeLearn.Learning.csproj CodeLearn.Learning/
COPY CodeLearn.Judge/CodeLearn.Judge.csproj CodeLearn.Judge/
COPY CodeLearn.AI/CodeLearn.AI.csproj CodeLearn.AI/
COPY CodeLearn.Analytics/CodeLearn.Analytics.csproj CodeLearn.Analytics/
RUN dotnet restore CodeLearn.sln

# Copy everything and publish
COPY . .
WORKDIR /src/CodeLearn.Api
RUN dotnet publish -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish .
USER $APP_UID

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /health HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n" >&3 && grep -q "200 OK" <&3'

ENTRYPOINT ["dotnet", "CodeLearn.Api.dll"]
