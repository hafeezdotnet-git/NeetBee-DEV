FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY ["Services/TutorialService/iTutor.TutorialService.csproj", "Services/TutorialService/"]
COPY ["Common/NeetBee.Common/iTutor.Common.csproj", "Common/NeetBee.Common/"]
COPY ["Modules/iTutor.Modules.Tutorial/iTutor.Modules.Tutorial.csproj", "Modules/iTutor.Modules.Tutorial/"]
RUN dotnet restore "Services/TutorialService/iTutor.TutorialService.csproj"

COPY . .
RUN dotnet publish "Services/TutorialService/iTutor.TutorialService.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "iTutor.TutorialService.dll"]
