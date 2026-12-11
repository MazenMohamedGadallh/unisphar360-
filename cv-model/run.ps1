# Starts the UniSphere CV model on http://localhost:8100 (the app's CvModel:BaseUrl).
# First time: python -m venv .venv; .venv\Scripts\pip install -r requirements.txt; .venv\Scripts\python -m cvmodel.train
Set-Location $PSScriptRoot
& .\.venv\Scripts\python.exe -m uvicorn service:app --host 127.0.0.1 --port 8100
