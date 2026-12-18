FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY ["Services/NotificationService/iTutor.NotificationService.csproj", "Services/NotificationService/"]
COPY ["Common/NeetBee.Common/iTutor.Common.csproj", "Common/NeetBee.Common/"]
COPY ["Modules/iTutor.Modules.Notification/iTutor.Modules.Notification.csproj", "Modules/iTutor.Modules.Notification/"]
RUN dotnet restore "Services/NotificationService/iTutor.NotificationService.csproj"

COPY . .
RUN dotnet publish "Services/NotificationService/iTutor.NotificationService.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "iTutor.NotificationService.dll"]
