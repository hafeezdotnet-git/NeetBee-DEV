FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY ["Web/WebApplication/iTutor.WebApplication.csproj", "Web/WebApplication/"]
COPY ["Common/NeetBee.Common/iTutor.Common.csproj", "Common/NeetBee.Common/"]
COPY ["Modules/iTutor.Modules.Authentication/iTutor.Modules.Authentication.csproj", "Modules/iTutor.Modules.Authentication/"]
COPY ["Modules/iTutor.Modules.Notification/iTutor.Modules.Notification.csproj", "Modules/iTutor.Modules.Notification/"]
COPY ["Modules/iTutor.Modules.Payment/iTutor.Modules.Payment.csproj", "Modules/iTutor.Modules.Payment/"]
COPY ["Modules/iTutor.Modules.Tutorial/iTutor.Modules.Tutorial.csproj", "Modules/iTutor.Modules.Tutorial/"]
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
