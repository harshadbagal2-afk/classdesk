FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY ClassDesk.slnx ./
COPY src/ClassDesk.Domain/ClassDesk.Domain.csproj src/ClassDesk.Domain/
COPY src/ClassDesk.Application/ClassDesk.Application.csproj src/ClassDesk.Application/
COPY src/ClassDesk.Infrastructure/ClassDesk.Infrastructure.csproj src/ClassDesk.Infrastructure/
COPY src/ClassDesk.Api/ClassDesk.Api.csproj src/ClassDesk.Api/
RUN dotnet restore src/ClassDesk.Api/ClassDesk.Api.csproj

COPY . .
RUN dotnet publish src/ClassDesk.Api/ClassDesk.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
RUN mkdir -p /app/uploads /app/data
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "ClassDesk.Api.dll"]
