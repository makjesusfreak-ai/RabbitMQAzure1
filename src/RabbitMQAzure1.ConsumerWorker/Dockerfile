# Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . .
RUN dotnet publish src/RabbitMQAzure1.ConsumerWorker/RabbitMQAzure1.ConsumerWorker.csproj -c Release -o /app/publish

# Run
FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "RabbitMQAzure1.ConsumerWorker.dll"]
