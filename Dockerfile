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
ENTRYPOINT ["dotnet", "CodeLearn.Api.dll"]
