"""Sample logic. Replace it with work that suits Python: data, documents or AI models."""

import re
from collections import Counter

from pydantic import BaseModel, Field

_WORD = re.compile(r"[^\W\d_]+(?:'[^\W\d_]+)?")
_SENTENCE_END = re.compile(r"[.!?]+(?:\s|$)")
_COMMON = frozenset(
    [
        "a",
        "an",
        "and",
        "are",
        "as",
        "at",
        "be",
        "but",
        "by",
        "for",
        "from",
        "in",
        "is",
        "it",
        "of",
        "on",
        "or",
        "that",
        "the",
        "this",
        "to",
        "was",
        "with",
    ]
)
_TOP = 5


class AnalyzeRequest(BaseModel):
    """Text to analyze."""

    text: str = Field(max_length=20_000)


class AnalyzeResponse(BaseModel):
    """The contract the API relies on. Add fields freely; do not remove or rename them."""

    words: int
    sentences: int
    top_terms: list[str]


def analyze(text: str) -> AnalyzeResponse:
    """Count words and sentences, and find the most frequent terms."""
    words = [w.lower() for w in _WORD.findall(text)]
    terms = Counter(w for w in words if w not in _COMMON)
    ranked = sorted(terms.items(), key=lambda t: (-t[1], t[0]))
    ends = len(_SENTENCE_END.findall(text))
    return AnalyzeResponse(
        words=len(words),
        sentences=max(ends, 1) if words else 0,
        top_terms=[term for term, _ in ranked[:_TOP]],
    )
