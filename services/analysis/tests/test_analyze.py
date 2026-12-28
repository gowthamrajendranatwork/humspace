import pytest

from app.analyze import analyze


def test_counts_words_sentences_and_terms() -> None:
    result = analyze("The cat sat. The cat ran! Did a dog bark?")
    assert result.words == 10
    assert result.sentences == 3
    assert result.top_terms[0] == "cat"
    assert "the" not in result.top_terms


@pytest.mark.parametrize("text", ["", "   ", "123 456"])
def test_text_without_words(text: str) -> None:
    result = analyze(text)
    assert (result.words, result.sentences, result.top_terms) == (0, 0, [])


def test_text_without_punctuation_is_one_sentence() -> None:
    assert analyze("no full stop here").sentences == 1
