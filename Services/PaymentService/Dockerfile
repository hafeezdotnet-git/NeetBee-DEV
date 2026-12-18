FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY ["Services/PaymentService/iTutor.PaymentService.csproj", "Services/PaymentService/"]
COPY ["Common/NeetBee.Common/iTutor.Common.csproj", "Common/NeetBee.Common/"]
COPY ["Modules/iTutor.Modules.Payment/iTutor.Modules.Payment.csproj", "Modules/iTutor.Modules.Payment/"]
RUN dotnet restore "Services/PaymentService/iTutor.PaymentService.csproj"

COPY . .
RUN dotnet publish "Services/PaymentService/iTutor.PaymentService.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "iTutor.PaymentService.dll"]
