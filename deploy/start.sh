#!/bin/sh
# The Python services run beside the app; the app reaches them on localhost (CvModel:BaseUrl, RagApi:BaseUrl).
cd /app/cv-model && /opt/py/bin/python -m uvicorn service:app --host 127.0.0.1 --port 8100 &
cd /app/rag-chatbot && /opt/py/bin/python -m uvicorn api:app --host 127.0.0.1 --port 8000 &
cd /app && exec dotnet UniSphere.Api.dll
