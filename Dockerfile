FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY EventBooking.Api/EventBooking.Api.csproj EventBooking.Api/
RUN dotnet restore EventBooking.Api/EventBooking.Api.csproj
COPY EventBooking.Api/ EventBooking.Api/
RUN dotnet publish EventBooking.Api/EventBooking.Api.csproj -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "EventBooking.Api.dll"]
