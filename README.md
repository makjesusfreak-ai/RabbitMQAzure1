# RabbitMQAzure1
A tiny Aspire-orchestrated .NET setup demonstrating MassTransit + RabbitMQ.

## Projects
- `src/RabbitMQAzure1.AppHost`: Aspire AppHost (orchestrates everything for local dev)
- `src/RabbitMQAzure1.ServiceDefaults`: Aspire service defaults (OTel, health checks, service discovery)
- `src/RabbitMQAzure1.Contracts`: Message contracts (shared)
- `src/RabbitMQAzure1.ProducerApi`: Minimal API that publishes `OrderSubmitted`
- `src/RabbitMQAzure1.ConsumerWorker`: Worker that consumes `OrderSubmitted`

## Run locally (Aspire orchestrates RabbitMQ via Docker)
Prereqs: Docker Desktop running.

```pwsh path=null start=null
dotnet run --project src/RabbitMQAzure1.AppHost
```

In the Aspire dashboard, open the `producerapi` endpoint and POST an order.

If you run the API outside Aspire, the default URL is the one in `src/RabbitMQAzure1.ProducerApi/Properties/launchSettings.json` (currently `http://localhost:5069`).

```pwsh path=null start=null
# Create an order and publish an OrderSubmitted event
curl -X POST http://localhost:5069/orders
```

You should see the consumer log that it consumed the message.

RabbitMQ Management UI will be available at the endpoint Aspire exposes for the `rabbitmq` resource.

## Run without Aspire (Docker Compose)
Start RabbitMQ:

```pwsh path=null start=null
docker compose up -d
```

Run the services in separate terminals:

```pwsh path=null start=null
dotnet run --project src/RabbitMQAzure1.ConsumerWorker
```

```pwsh path=null start=null
dotnet run --project src/RabbitMQAzure1.ProducerApi
```

Then POST an order (API default is `http://localhost:5069`):

```pwsh path=null start=null
curl -X POST http://localhost:5069/orders
```

RabbitMQ UI: http://localhost:15672 (guest/guest)

## Kubernetes
This repo includes a basic RabbitMQ manifest at `k8s/rabbitmq.yaml`.

### 1) Create/enable a local cluster
Enable Kubernetes in Docker Desktop (recommended on Windows) or install a local cluster tool (kind/minikube).

### 2) Build service images
For Docker Desktop Kubernetes on Windows, building locally is usually enough (the cluster can use locally-built images).

```pwsh path=null start=null
docker build -f src/RabbitMQAzure1.ProducerApi/Dockerfile -t rabbitmqazure1/producerapi:dev .
docker build -f src/RabbitMQAzure1.ConsumerWorker/Dockerfile -t rabbitmqazure1/consumerworker:dev .
```

### 3) Deploy RabbitMQ + services
```pwsh path=null start=null
kubectl apply -f k8s/rabbitmq.yaml
kubectl apply -f k8s/producerapi.yaml
kubectl apply -f k8s/consumerworker.yaml

kubectl rollout status deploy/rabbitmq
kubectl rollout status deploy/producerapi
kubectl rollout status deploy/consumerworker
```

### 4) Publish Aspire app as Kubernetes manifests (optional)
Aspire can generate K8s output via the Aspire CLI. One typical workflow:

```pwsh path=null start=null
aspire publish --project src/RabbitMQAzure1.AppHost -o k8s/aspire-publish --publisher kubernetes
```

### 5) Port-forward for testing
```pwsh path=null start=null
# RabbitMQ management
kubectl port-forward svc/rabbitmq 15672:15672

# Producer API
kubectl port-forward svc/producerapi 5069:80

curl -X POST http://localhost:5069/orders
```

RabbitMQ UI: http://localhost:15672
