FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY ["Web/WebApplication/iTutor.WebApplication.csproj", "Web/WebApplication/"]
COPY ["Common/NeetBee.Common/iTutor.Common.csproj", "Common/NeetBee.Common/"]
RUN dotnet restore "Web/WebApplication/iTutor.WebApplication.csproj"

COPY . .
RUN dotnet publish "Web/WebApplication/iTutor.WebApplication.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "iTutor.WebApplication.dll"]
