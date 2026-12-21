"""Вердикты Python jsonschema (draft 2020-12) для cases.json; пишет jsonschema.json рядом.

Запуск из корня репозитория: py Tests/unit/AI.Agents.Contracts.Tests/SchemaCases/check_jsonschema.py
Пути — json_path jsonschema; у required и additionalProperties путь доводится до самого поля, как у ResponseSchema.
"""
import json
import pathlib
from importlib.metadata import version

from jsonschema import Draft202012Validator

HERE = pathlib.Path(__file__).parent


def child(path, name):
    plain = name[:1].isascii() and name[:1].isalpha() and all(c.isascii() and (c.isalnum() or c == "_") for c in name)
    return f"{path}.{name}" if plain else path + "['" + name.replace("\\", "\\\\").replace("'", "\\'") + "']"


def issues(error):
    """Нарушение и все нарушения веток (context) — плоско, путями до поля."""
    found = []
    if error.validator == "required":
        found += [{"path": child(error.json_path, n), "keyword": "required"} for n in error.validator_value if n not in error.instance]
    elif error.validator == "additionalProperties" and error.validator_value is False:
        declared = error.schema.get("properties", {})
        found += [{"path": child(error.json_path, n), "keyword": "additionalProperties"} for n in error.instance if n not in declared]
    else:
        found.append({"path": error.json_path, "keyword": error.validator})
    for sub in error.context or []:
        found += issues(sub)
    return found


def main():
    schemas = json.loads((HERE / "schemas.json").read_text(encoding="utf-8"))
    cases = json.loads((HERE / "cases.json").read_text(encoding="utf-8"))["cases"]
    verdicts = {}
    for case in cases:
        validator = Draft202012Validator(schemas[case["schema"]])
        errors = [i for e in validator.iter_errors(case["value"]) for i in issues(e)]
        verdicts[case["name"]] = {"valid": not errors, "issues": sorted(errors, key=lambda i: (i["path"], i["keyword"]))}
    result = {"jsonschema": version("jsonschema"), "verdicts": verdicts}
    (HERE / "jsonschema.json").write_text(json.dumps(result, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
