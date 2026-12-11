"""Text normalisation that matches how the resume-atlas training text was cleaned.

The dataset deletes punctuation inside words (ASP.NET -> aspnet, 2016-2018 -> 20162018),
lowercases everything and drops English stop words; CVs at prediction time must look the same.
"""
import re

from sklearn.feature_extraction.text import ENGLISH_STOP_WORDS

_JOINERS = re.compile(r"[.'’#+\-]")
_SEPARATORS = re.compile(r"[^a-z0-9]+")


def normalize(text: str) -> str:
    text = _JOINERS.sub("", (text or "").lower())
    return " ".join(t for t in _SEPARATORS.split(text) if len(t) > 1 and t not in ENGLISH_STOP_WORDS)


def tokens(text: str) -> set[str]:
    return set(normalize(text).split())
