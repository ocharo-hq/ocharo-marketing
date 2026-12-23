# scripts/

Repo-local dev/ops scripts; each sits beside this lead doc.

| Script | Does |
|---|---|
| `check-public-artifact.py` | Builds Atlas, Wear, Blog or Catalogue from isolated export fixtures and checks its manifest, addresses and refusals, after the public pages' script test (`publications.test.mjs`); CI's `Public artifacts` check runs it for all four from the frontend workspace root |
| `blog/` | Blog companion scripts |
