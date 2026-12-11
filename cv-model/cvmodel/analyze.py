"""Analyse one CV against the standard of the field the person is applying in."""
import json
import re
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

import joblib
import numpy as np

from .text import normalize

ARTIFACTS = Path(__file__).resolve().parent.parent / "artifacts"
MODEL_VERSION = "unisphere-cv-model-1"

_SECTIONS = {
    "Experience": r"experience|employment|work history|internship",
    "Education": r"education|academic|qualification",
    "Skills": r"skills|technical skills|competenc|technologies",
    "Projects": r"projects?|portfolio",
    "Summary": r"summary|profile|objective|about me",
    "Certifications": r"certifications?|certificates?|courses|licen[cs]es",
}
_EMAIL = re.compile(r"[\w.+-]+@[\w-]+\.[\w.]+")
_PHONE = re.compile(r"\+?\d[\d\s().-]{7,}\d")
_LINKS = re.compile(r"linkedin\.com|github\.com", re.I)
_METRIC = re.compile(
    r"\b\d+(?:[.,]\d+)?\+?\s?(?:%|percent|x\b|k\b|m\b|million|thousand|users|clients|customers|hours|days|weeks|projects|people|"
    r"students|members|teams|apps|applications|features|models|records|requests|downloads|branches|countries|accuracy)", re.I)


@dataclass(frozen=True)
class Model:
    pipeline: object
    standards: dict
    metrics: dict

    @property
    def fields(self) -> list[str]:
        return list(self.pipeline.classes_)


@lru_cache(maxsize=1)
def load_model(path: Path = ARTIFACTS) -> Model:
    return Model(
        joblib.load(path / "model.joblib"),
        json.loads((path / "standards.json").read_text(encoding="utf-8")),
        json.loads((path / "metrics.json").read_text(encoding="utf-8")),
    )


def _grams(normalized: str) -> set[str]:
    words = normalized.split()
    return set(words) | {f"{a} {b}" for a, b in zip(words, words[1:])}


def _sections(raw: str) -> list[str]:
    # A heading is a short line that starts with the section word.
    lines = [l.strip().lower() for l in raw.splitlines() if 0 < len(l.strip()) <= 40]
    found = [name for name, pattern in _SECTIONS.items() if any(re.match(rf"^[\W\d]*({pattern})\b", l) for l in lines)]
    if not found:
        # Text extracted from some PDFs loses line breaks; fall back to the words appearing at all.
        text = raw.lower()
        found = [name for name, pattern in _SECTIONS.items() if re.search(rf"\b({pattern})\b", text)]
    return found


_GENERIC = {"developer", "engineer", "engineering", "manager", "management", "specialist", "senior", "junior", "job", "jobs"}
# Common job words that are not in any field's name; keys are normalized words or word pairs.
_ALIASES = {
    "ai": "Data Science", "artificial intelligence": "Data Science", "ml": "Data Science", "machine learning": "Data Science",
    "deep learning": "Data Science", "nlp": "Data Science", "computer vision": "Data Science", "data scientist": "Data Science",
    "data analyst": "Data Science", "data analysis": "Data Science", "backend": "Information Technology",
    "back end": "Information Technology", "full stack": "Web Designing", "fullstack": "Web Designing",
    "frontend": "React Developer", "front end": "React Developer", "cybersecurity": "Network Security Engineer",
    "cyber security": "Network Security Engineer", "qa": "Testing", "tester": "Testing", "lawyer": "Advocate",
    "legal": "Advocate", "hr": "Human Resources", "recruiter": "Human Resources", "marketing": "Digital Media",
    "graphic design": "Designing", "ui ux": "Designing", "ux": "Designing", "project manager": "PMO",
    "csharp": "DotNet Developer", "aspnet": "DotNet Developer",
}


def resolve_field(model: Model, target: str | None) -> tuple[str | None, str]:
    """Maps what the graduate typed to one of the model's fields.

    Returns (field, how): how is "exact", "closest", "unrecognised" (nothing usable, e.g. no English words) or "cv" (left empty).
    """
    if not target or not target.strip():
        return None, "cv"
    wanted = target.strip().lower()
    exact = next((f for f in model.fields if f.lower() == wanted), None)
    if exact:
        return exact, "exact"
    # Normalizing would turn ".NET" into "net" and drop "C#" entirely, so name them first.
    typed = normalize(wanted.replace(".net", " dotnet ").replace("c#", " csharp "))
    if not typed:
        return None, "unrecognised"
    grams = _grams(typed)
    specific = {g for g in grams if g not in _GENERIC}
    proba = model.pipeline.predict_proba([typed])[0]
    scores, evidence = {}, {}
    names = {f: _grams(normalize(f)) - _GENERIC for f in model.fields}
    # A word in many fields ("web") says less about which field is meant than one in a single field ("dotnet").
    spread = {g: sum(1 for f in model.fields if g in names[f] or any(t["term"] == g for t in model.standards[f]["terms"]))
              for g in specific}
    for i, field in enumerate(model.fields):
        named = sum(1 / max(1, spread[g]) for g in specific & names[field])
        standard = sum(t["share"] for t in model.standards[field]["terms"] if t["term"] in specific)
        alias = sum(1 for g in specific if _ALIASES.get(g) == field)
        evidence[field] = 2 * named + 2 * alias + standard
        scores[field] = evidence[field] + float(proba[i])
    best = max(scores, key=scores.get)
    # With no word from the field's name, aliases or standard, the classifier's guess alone must be confident,
    # and it counts only if the words are in its vocabulary (an empty vector just returns the default class).
    known = model.pipeline.named_steps["tfidf"].transform([typed]).nnz > 0
    confident = evidence[best] > 0 or (known and proba[model.fields.index(best)] >= 0.7)
    return (best, "closest") if confident else (None, "unrecognised")


def analyze(raw_text: str, target_field: str | None = None, model: Model | None = None) -> dict:
    model = model or load_model()
    normalized = normalize(raw_text)
    words = len(raw_text.split())
    if len(normalized.split()) < 20:
        raise ValueError("The CV has too little readable text to analyse. Upload a text-based PDF or paste the text.")

    proba = model.pipeline.predict_proba([normalized])[0]
    order = np.argsort(-proba)
    classes = model.fields
    predicted = classes[order[0]]
    resolved, matched_by = resolve_field(model, target_field)
    field = resolved or predicted
    field_probability = float(proba[classes.index(field)])

    grams = _grams(normalized)
    terms = model.standards[field]["terms"]
    matched = [t for t in terms if t["term"] in grams]
    missing = [t for t in terms if t["term"] not in grams]
    total_share = sum(t["share"] for t in terms) or 1.0
    coverage = sum(t["share"] for t in matched) / total_share

    sections = _sections(raw_text)
    metrics = len(_METRIC.findall(raw_text))
    has_contact = bool(_EMAIL.search(raw_text) or _PHONE.search(raw_text))
    has_links = bool(_LINKS.search(raw_text))

    def section_points(name: str, max_points: int) -> tuple[int, str]:
        ok = name in sections
        return (max_points if ok else 0), ("Found." if ok else "No heading found for it.")

    breakdown = []

    def add(criterion: str, points: float, max_points: int, reason: str) -> None:
        breakdown.append({"criterion": criterion, "points": int(round(points)), "max": max_points, "reason": reason})

    add(f"{field} keywords", coverage * 40, 40,
        f"Covers {coverage:.0%} of what {field} CVs usually show ({len(matched)} of {len(terms)} key terms, weighted by how common each is).")
    add("Fit with the field", min(1.0, field_probability / 0.5) * 20, 20,
        f"The model rates this CV {field_probability:.0%} likely to be a {field} CV.")
    for name, max_points in (("Experience", 6), ("Education", 5), ("Skills", 5), ("Summary", 2), ("Projects", 2)):
        points, reason = section_points(name, max_points)
        add(f"{name} section", points, max_points, reason)
    add("Measurable results", min(metrics, 3) / 3 * 10, 10, f"{metrics} measurable result(s), such as numbers or percentages.")
    add("Contact details", (3 if has_contact else 0) + (2 if has_links else 0), 5,
        ("Email or phone found. " if has_contact else "No email or phone found. ") +
        ("LinkedIn or GitHub link found." if has_links else "No LinkedIn or GitHub link."))
    length_points = 5 if 250 <= words <= 1200 else 3 if 150 <= words <= 1800 else 0
    add("Length", length_points, 5, f"{words} words. Most strong CVs are 250 to 1,200 words.")
    score = int(round(sum(b["points"] for b in breakdown)))

    strengths, weaknesses, suggestions = [], [], []
    if coverage >= 0.5:
        strengths.append(f"Strong match with the {field} standard: covers {coverage:.0%} of the field's key terms.")
    else:
        weaknesses.append(f"Covers only {coverage:.0%} of the key terms {field} CVs usually include.")
    if matched:
        strengths.append("Shows field keywords: " + ", ".join(t["term"] for t in matched[:8]) + ".")
    if missing:
        top_missing = [t["term"] for t in sorted(missing, key=lambda t: -t["share"])[:8]]
        suggestions.append("If they are true for you, mention: " + ", ".join(top_missing) + ".")
    if predicted != field:
        weaknesses.append(f"Reads more like a {predicted} CV than a {field} CV. Lead with your {field} experience.")
    elif field_probability >= 0.5:
        strengths.append(f"Clearly reads as a {field} CV.")
    for name in ("Experience", "Education", "Skills"):
        if name not in sections:
            weaknesses.append(f"No clear {name} section heading.")
            suggestions.append(f"Add a section titled \"{name}\" so screening systems can find it.")
    if metrics >= 3:
        strengths.append(f"Backs up achievements with {metrics} measurable results.")
    else:
        weaknesses.append("Few measurable results.")
        suggestions.append("Add numbers to your achievements, for example users served, time saved or a percentage improved.")
    if not has_contact:
        weaknesses.append("No email or phone number found.")
        suggestions.append("Put your email and phone number at the top.")
    if not has_links:
        suggestions.append("Add your LinkedIn profile, and GitHub if you build software.")
    if length_points < 5:
        (weaknesses if words < 250 else suggestions).append(
            "The CV is short; describe your experience and projects in more detail." if words < 250
            else "Trim the CV to the most relevant 1 to 2 pages.")

    top_fields = [{"field": classes[i], "probability": round(float(proba[i]), 3)} for i in order[:3]]
    assessment = (f"This CV reads most like a {predicted} CV ({proba[order[0]]:.0%} confidence). "
                  f"Measured against the {field} standard it scores {score}/100 and covers {coverage:.0%} of the field's key terms.")
    return {
        "assessment": assessment,
        "score": score,
        "predictedField": predicted,
        "field": field,
        "requestedField": target_field.strip() if target_field and target_field.strip() else None,
        "fieldMatchedBy": matched_by,
        "fieldProbability": round(field_probability, 3),
        "topFields": top_fields,
        "breakdown": breakdown,
        "matchedTerms": [t["term"] for t in matched],
        "missingTerms": [t["term"] for t in sorted(missing, key=lambda t: -t["share"])],
        "sections": sections,
        "strengths": strengths,
        "weaknesses": weaknesses,
        "suggestions": suggestions,
        "modelVersion": MODEL_VERSION,
        "modelAccuracy": model.metrics.get("accuracy"),
    }
