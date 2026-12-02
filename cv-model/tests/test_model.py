"""Checks for the trained CV model and its HTTP service. Run from cv-model/:  .venv/Scripts/python -m pytest -q"""
import json
from pathlib import Path

import pytest
from fastapi.testclient import TestClient

from cvmodel.analyze import analyze, load_model
from cvmodel.text import normalize
from service import app

ARTIFACTS = Path(__file__).resolve().parent.parent / "artifacts"

DOTNET_CV = """Omar Hassan
omar@example.com | +20 100 123 4567 | linkedin.com/in/omar
Summary
.NET developer building web applications with ASP.NET MVC and SQL Server.
Experience
Software Developer, Acme (2022 - 2024)
- Built ASP.NET MVC and Web API services in C# with Entity Framework for 12,000 users.
- Wrote SQL Server stored procedures and cut report time by 40%.
- Built front ends with JavaScript, jQuery, HTML and CSS.
Education
BSc Computer Science, Helwan University, 2022
Skills
C#, ASP.NET, MVC, .NET Framework, SQL Server, Entity Framework, WCF, JavaScript, jQuery, HTML, CSS, Git
Projects
Inventory system in ASP.NET Core used by 3 branches.
"""

ACCOUNTANT_CV = """Sara Ali
sara@example.com
Summary
Accountant with 5 years in general ledger, reconciliations and financial statements.
Experience
Senior Accountant, Delta Retail (2019 - 2024)
- Prepared monthly financial statements and account reconciliations for 4 entities.
- Managed accounts payable and accounts receivable, payroll and tax filings.
- Reduced month-end close from 10 days to 6 days.
Education
BCom Accounting, Cairo University
Skills
General ledger, QuickBooks, Excel, tax, payroll, budgeting, auditing
"""


def test_metrics_meet_the_bar():
    metrics = json.loads((ARTIFACTS / "metrics.json").read_text())
    assert metrics["fields"] == 43
    assert metrics["accuracy"] >= 0.82  # held-out 20%, never seen in training
    assert metrics["top3Accuracy"] >= 0.93


def test_normalize_matches_the_dataset_style():
    assert normalize("Senior ASP.NET / C# Dev, 2016-2018. The Node.js APIs") == "senior aspnet dev 20162018 nodejs apis"


@pytest.mark.parametrize("cv, field", [(DOTNET_CV, "DotNet Developer"), (ACCOUNTANT_CV, "Accountant")])
def test_recognises_the_field(cv, field):
    result = analyze(cv)
    assert field in [f["field"] for f in result["topFields"]]
    assert result["predictedField"] == field


def test_score_is_explained_and_adds_up():
    result = analyze(DOTNET_CV)
    assert 0 <= result["score"] <= 100
    assert result["score"] == sum(b["points"] for b in result["breakdown"])
    assert all(0 <= b["points"] <= b["max"] for b in result["breakdown"])
    assert sum(b["max"] for b in result["breakdown"]) == 100
    assert {"Experience", "Education", "Skills", "Summary", "Projects"} <= set(result["sections"])
    assert "aspnet" in result["matchedTerms"]


def test_target_field_changes_the_standard():
    own = analyze(DOTNET_CV, "DotNet Developer")
    other = analyze(DOTNET_CV, "Accountant")
    assert own["field"] == "DotNet Developer" and other["field"] == "Accountant"
    assert own["score"] > other["score"]
    assert any("Reads more like" in w for w in other["weaknesses"])


def test_a_weak_cv_scores_lower_and_gets_advice():
    weak = "Developer. I know computers and some programming. Looking for a job in software development companies."
    weak = (weak + " ") * 3
    result = analyze(weak, "DotNet Developer")
    assert result["score"] < analyze(DOTNET_CV, "DotNet Developer")["score"]
    assert any("Experience" in s for s in result["suggestions"])
    assert any("email" in w.lower() for w in result["weaknesses"])


def test_measurable_results_are_counted_but_dates_are_not():
    from cvmodel.analyze import _METRIC
    assert len(_METRIC.findall("Served 12,000 users, cut time by 40%, shipped 10+ projects for 3 teams")) == 4
    assert _METRIC.findall("Software Developer, Acme (2022 - 2024), +20 100 123 4567") == []


@pytest.mark.parametrize("typed, field, how", [
    ("Human Resources", "Human Resources", "exact"),
    ("asp.net developer", "DotNet Developer", "closest"),
    ("C# developer", "DotNet Developer", "closest"),
    ("AI engineer", "Data Science", "closest"),
    ("accounting", "Accountant", "closest"),
    ("QA tester", "Testing", "closest"),
    ("Java", "Java Developer", "closest"),
    ("developer", None, "unrecognised"),
    ("nurse", None, "unrecognised"),
    ("محاسب", None, "unrecognised"),
    ("", None, "cv"),
])
def test_typed_field_maps_to_the_closest_model_field(typed, field, how):
    from cvmodel.analyze import resolve_field
    assert resolve_field(load_model(), typed) == (field, how)


def test_too_little_text_is_rejected():
    with pytest.raises(ValueError):
        analyze("hello world")


def test_service_endpoints():
    client = TestClient(app)
    assert client.get("/health").json()["status"] == "ok"
    fields = client.get("/fields").json()
    assert len(fields) == 43 and "DotNet Developer" in fields
    ok = client.post("/analyze", json={"text": DOTNET_CV, "targetField": "dotnet developer"})
    assert ok.status_code == 200 and ok.json()["field"] == "DotNet Developer"
    typed = client.post("/analyze", json={"text": DOTNET_CV, "targetField": ".NET web developer"}).json()
    assert typed["field"] == "DotNet Developer" and typed["fieldMatchedBy"] == "closest"
    assert typed["requestedField"] == ".NET web developer"
    unknown = client.post("/analyze", json={"text": DOTNET_CV, "targetField": "Astronaut"}).json()
    assert unknown["fieldMatchedBy"] == "unrecognised" and unknown["field"] == unknown["predictedField"]
    assert client.post("/analyze", json={"text": "too short"}).status_code == 422


def test_every_field_has_a_learned_standard():
    model = load_model()
    for field in model.fields:
        assert len(model.standards[field]["terms"]) >= 15, field
