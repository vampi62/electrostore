FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

# Provided by BuildKit: amd64 or arm64
ARG TARGETARCH

WORKDIR /app

COPY electrostoreAPI.csproj .
RUN dotnet restore -a "$TARGETARCH" --os linux-musl

COPY Constants/ Constants/
COPY Controllers/ Controllers/
COPY DTO/ DTO/
COPY Enums/ Enums/
COPY Extensions/ Extensions/
COPY Middleware/ Middleware/
COPY Migrations/ Migrations/
COPY Models/ Models/
COPY Grpc/ Grpc/
COPY Kafka/ Kafka/
COPY Services/ Services/
COPY Validators/ Validators/
COPY ApplicationDbContext.cs Mapper.cs Program.cs SwaggerClass.cs ./

# Publish for the runtime platform only, otherwise the native libraries of every OS are shipped.
# librdkafka/ (Windows DLLs) and the CentOS build are copied by librdkafka.redist but unused on Alpine
RUN dotnet publish -c Release -a "$TARGETARCH" --os linux-musl --self-contained false --no-restore \
        -p:UseAppHost=false -p:SatelliteResourceLanguages=en -o out \
    && rm -rf out/librdkafka out/centos8-librdkafka.so

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime

WORKDIR /app

RUN apk add --no-cache curl libc6-compat librdkafka

COPY --from=build --chown=3216:3216 /app/out .

RUN mkdir -p /app/wwwroot && chown 3216:3216 /app /app/wwwroot

USER 3216:3216

EXPOSE 5000
EXPOSE 5001

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD curl -f http://127.0.0.1:5000/health || exit 1

CMD ["dotnet", "electrostoreAPI.dll"]
