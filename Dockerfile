# One container for the whole demo: the Blazor app (5080) plus the CV model (8100) and RAG (8000) services it calls on localhost.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY UniSphere.Api.csproj .
RUN dotnet restore UniSphere.Api.csproj
COPY . .
RUN dotnet publish UniSphere.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update && apt-get install -y --no-install-recommends python3 python3-venv && rm -rf /var/lib/apt/lists/*
# Same versions the CV model was trained with, so the saved model loads.
RUN python3 -m venv /opt/py && /opt/py/bin/pip install --no-cache-dir \
    scikit-learn==1.9.1 numpy==2.5.5 scipy==1.18.1 joblib==1.6.0 fastapi==0.165.0 uvicorn==0.55.0 pydantic==2.14.4
WORKDIR /app
COPY --from=build /app .
# Startup reads these from the content root: course catalogs, study notes, demo materials.
COPY Data ./Data
COPY App_Data ./App_Data
COPY cv-model/cvmodel ./cv-model/cvmodel
COPY cv-model/artifacts ./cv-model/artifacts
COPY cv-model/service.py ./cv-model/
COPY rag-chatbot/api.py ./rag-chatbot/
COPY deploy/start.sh /start.sh
RUN sed -i 's/\r$//' /start.sh && chmod +x /start.sh
ENV ASPNETCORE_URLS=http://0.0.0.0:5080 ASPNETCORE_ENVIRONMENT=Production
EXPOSE 5080
CMD ["/start.sh"]
