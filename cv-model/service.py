"""HTTP service for the UniSphere CV model.

Run:  .venv/Scripts/python -m uvicorn service:app --port 8100
"""
from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, Field

from cvmodel.analyze import analyze, load_model

app = FastAPI(title="UniSphere CV model")


class AnalyzeRequest(BaseModel):
    text: str = Field(min_length=1, max_length=200_000)
    # Free text: the graduate's own words for the field; mapped to the closest of the model's fields.
    targetField: str | None = Field(default=None, max_length=120)


@app.get("/health")
def health() -> dict:
    model = load_model()
    return {"status": "ok", "fields": len(model.fields), "accuracy": model.metrics.get("accuracy")}


@app.get("/fields")
def fields() -> list[str]:
    return sorted(load_model().fields)


@app.post("/analyze")
def analyze_cv(request: AnalyzeRequest) -> dict:
    try:
        return analyze(request.text, request.targetField, load_model())
    except ValueError as ex:
        raise HTTPException(status_code=422, detail=str(ex)) from ex
