"""HTTP service for the UniSphere CV model.

Run:  .venv/Scripts/python -m uvicorn service:app --port 8100
"""
from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, Field

from cvmodel.analyze import analyze, load_model

app = FastAPI(title="UniSphere CV model")


class AnalyzeRequest(BaseModel):
    text: str = Field(min_length=1, max_length=200_000)
    targetField: str | None = None


@app.get("/health")
def health() -> dict:
    model = load_model()
    return {"status": "ok", "fields": len(model.fields), "accuracy": model.metrics.get("accuracy")}


@app.get("/fields")
def fields() -> list[str]:
    return sorted(load_model().fields)


@app.post("/analyze")
def analyze_cv(request: AnalyzeRequest) -> dict:
    model = load_model()
    if request.targetField and request.targetField.strip().lower() not in {f.lower() for f in model.fields}:
        raise HTTPException(status_code=400, detail=f"Unknown field: {request.targetField}")
    try:
        return analyze(request.text, request.targetField, model)
    except ValueError as ex:
        raise HTTPException(status_code=422, detail=str(ex)) from ex
