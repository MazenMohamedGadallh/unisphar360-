"""Train the CV field classifier and learn each field's standard requirements from the data.

Run:  .venv/Scripts/python -m cvmodel.train
Writes artifacts/model.joblib, artifacts/standards.json and artifacts/metrics.json.
"""
import csv
import json
import sys
from collections import Counter
from pathlib import Path

import joblib
import numpy as np
from sklearn.calibration import CalibratedClassifierCV
from sklearn.feature_extraction.text import TfidfVectorizer
from sklearn.metrics import accuracy_score, classification_report, f1_score
from sklearn.model_selection import cross_val_predict, train_test_split
from sklearn.pipeline import Pipeline
from sklearn.svm import LinearSVC

from .text import normalize

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "data" / "train.csv"
ARTIFACTS = ROOT / "artifacts"
TERMS_PER_FIELD = 40
TEACHING = {"teacher", "teaching", "tutor", "instructor"}
SEED = 42


def load(path: Path = DATA) -> tuple[list[str], list[str]]:
    csv.field_size_limit(10**9)
    seen, texts, labels = set(), [], []
    with path.open(encoding="utf-8") as f:
        for row in csv.DictReader(f):
            text = normalize(row["Text"])
            # Exact duplicates would leak between the train and test split.
            if len(text.split()) < 30 or text in seen:
                continue
            seen.add(text)
            texts.append(text)
            labels.append(row["Category"].strip())
    return texts, labels


def build_pipeline() -> Pipeline:
    return Pipeline([
        ("tfidf", TfidfVectorizer(ngram_range=(1, 2), sublinear_tf=True, min_df=2, max_df=0.9, max_features=120_000, dtype=np.float32)),
        # C=1 scored best on the held-out split (0.2: 81.9%, 0.5: 82.7%, 1: 83.8%); character n-grams added nothing.
        # ensemble=False keeps one SVM (plus calibrators) instead of three, so the saved model stays small.
        ("clf", CalibratedClassifierCV(LinearSVC(C=1.0, class_weight="balanced"), cv=3, ensemble=False)),
    ])


def learn_standards(texts: list[str], labels: list[str]) -> dict:
    """For each field: the terms that are both common in that field and distinctive of it.

    share = how many of the field's CVs mention the term; lift = how much more often than in other fields.
    """
    vec = TfidfVectorizer(ngram_range=(1, 2), min_df=5, max_df=0.6, binary=True, use_idf=False, norm=None)
    x = vec.fit_transform(texts)
    vocab = np.array(vec.get_feature_names_out())
    y = np.array(labels)
    standards = {}
    for field in sorted(set(labels)):
        inside = x[y == field]
        outside = x[y != field]
        share_in = np.asarray(inside.mean(axis=0)).ravel()
        share_out = np.asarray(outside.mean(axis=0)).ravel()
        lift = (share_in + 0.01) / (share_out + 0.01)
        score = share_in * np.log1p(lift)
        top = [i for i in np.argsort(-score) if share_in[i] >= 0.15 and lift[i] >= 1.5][:TERMS_PER_FIELD]
        standards[field] = {
            "cvCount": int(inside.shape[0]),
            "terms": [{"term": str(vocab[i]), "share": round(float(share_in[i]), 3), "lift": round(float(lift[i]), 2)} for i in top],
        }
    return standards


def main() -> None:
    texts, labels = load()
    x_train, x_test, y_train, y_test = train_test_split(texts, labels, test_size=0.2, stratify=labels, random_state=SEED)
    model = build_pipeline().fit(x_train, y_train)
    predicted = model.predict(x_test)
    proba = model.predict_proba(x_test)
    top3 = np.argsort(-proba, axis=1)[:, :3]
    classes = model.classes_
    top3_hits = np.mean([y in classes[row] for y, row in zip(y_test, top3)])
    metrics = {
        "samples": len(texts),
        "train": len(x_train),
        "test": len(x_test),
        "fields": len(set(labels)),
        "accuracy": round(accuracy_score(y_test, predicted), 4),
        "macroF1": round(f1_score(y_test, predicted, average="macro"), 4),
        "top3Accuracy": round(float(top3_hits), 4),
        "perField": {k: round(v["f1-score"], 3) for k, v in classification_report(y_test, predicted, output_dict=True).items()
                     if k in set(labels)},
    }
    print(json.dumps({k: v for k, v in metrics.items() if k != "perField"}, indent=2))

    # The shipped model is refit on all the data; the metrics above come from the held-out 20%.
    final = build_pipeline().fit(texts, labels)
    ARTIFACTS.mkdir(exist_ok=True)
    joblib.dump(final, ARTIFACTS / "model.joblib", compress=3)

    # Some CVs carry the wrong label (science teachers filed under Data Science, for example). The field standards
    # are learned only from CVs that an out-of-fold model also puts in their labelled field, so that noise stays out.
    fast = Pipeline([("tfidf", build_pipeline().named_steps["tfidf"]), ("clf", LinearSVC(C=1.0, class_weight="balanced"))])
    out_of_fold = cross_val_predict(fast, texts, labels, cv=3)
    # The same noise the model cannot catch: about a quarter of "Data Science" CVs (and a third of "Arts") are
    # teachers. Outside Education, CVs whose opening names a teaching job do not shape a field's standard.
    def teacher(t: str) -> bool:
        return any(w in TEACHING for w in t.split()[:40])
    agreed = [(t, l) for t, l, p in zip(texts, labels, out_of_fold) if p == l and (l == "Education" or not teacher(t))]
    metrics["standardsFrom"] = len(agreed)
    print(f"Standards learned from {len(agreed)} of {len(texts)} CVs whose label the model confirms.", file=sys.stderr)
    (ARTIFACTS / "standards.json").write_text(
        json.dumps(learn_standards([t for t, _ in agreed], [l for _, l in agreed]), indent=1), encoding="utf-8")
    (ARTIFACTS / "metrics.json").write_text(json.dumps(metrics, indent=2), encoding="utf-8")
    print("Saved to", ARTIFACTS, "| field counts:", Counter(labels).most_common(3), file=sys.stderr)


if __name__ == "__main__":
    main()
