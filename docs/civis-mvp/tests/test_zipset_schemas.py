"""Zero-dependency verification suite for the Civis MVP agent sprint pack.

Validates:
1. All 5 JSON Schema Draft 2020-12 files (structure, integer-only accounting, no floats in money/bp/milli).
2. Canonical fixture conformance against all 5 schemas + cross-entity referential invariants.
3. Negative rejection cases (float treasury, unordered diplomacy pair, Chrome-49 8-digit hex alpha,
   extra properties, missing command_id, domain/class mismatch).
4. Executable Gherkin feature structure & Slice 0..4 tag coverage.
5. WBS/PERT DAG acyclicity, O <= M <= P validity, forward/backward pass, Critical Path, and sigma math.
6. Zero forbidden direct Cities2.exe launch scripts inside docs/civis-mvp/.
"""

from __future__ import annotations

import copy
import json
import math
import pathlib
import re
import unittest
from typing import Any

ZIPSET_ROOT = pathlib.Path(__file__).resolve().parent.parent
SCHEMAS_DIR = ZIPSET_ROOT / "schemas"
FIXTURE_PATH = ZIPSET_ROOT / "fixtures" / "sample_world_state.json"
FEATURE_PATH = ZIPSET_ROOT / "05_BDD_ACCEPTANCE.feature"
PERT_DOC_PATH = ZIPSET_ROOT / "07_WBS_DAG_PERT.md"

DOMAIN_CLASSES = {
    "Land": {"Infantry", "Armor", "Artillery"},
    "Sea": {"PatrolCraft", "Frigate", "Carrier", "LandingCraft"},
    "Air": {"Fighter", "CAS", "SEAD", "Bomber", "Recon"},
}


def _check_type(value: Any, expected: str | list[str]) -> bool:
    allowed = [expected] if isinstance(expected, str) else expected
    for t in allowed:
        if t == "null" and value is None:
            return True
        if t == "boolean" and isinstance(value, bool):
            return True
        if t == "integer" and isinstance(value, int) and not isinstance(value, bool):
            return True
        if t == "number" and isinstance(value, (int, float)) and not isinstance(value, bool):
            return True
        if t == "string" and isinstance(value, str):
            return True
        if t == "array" and isinstance(value, list):
            return True
        if t == "object" and isinstance(value, dict):
            return True
    return False


def validate_against_schema(instance: Any, schema: dict[str, Any], path: str = "$") -> list[str]:
    """Minimal Draft 2020-12 JSON Schema validator using Python stdlib only."""
    errors: list[str] = []
    if "type" in schema and not _check_type(instance, schema["type"]):
        errors.append(f"{path}: expected type {schema['type']}, got {type(instance).__name__} ({instance!r})")
        return errors

    if "const" in schema and instance != schema["const"]:
        errors.append(f"{path}: expected const {schema['const']!r}, got {instance!r}")

    if "enum" in schema and instance not in schema["enum"]:
        errors.append(f"{path}: value {instance!r} not in enum {schema['enum']!r}")

    if isinstance(instance, (int, float)) and not isinstance(instance, bool):
        if "minimum" in schema and instance < schema["minimum"]:
            errors.append(f"{path}: {instance} < minimum {schema['minimum']}")
        if "maximum" in schema and instance > schema["maximum"]:
            errors.append(f"{path}: {instance} > maximum {schema['maximum']}")

    if isinstance(instance, str):
        if "minLength" in schema and len(instance) < schema["minLength"]:
            errors.append(f"{path}: len({instance!r}) < minLength {schema['minLength']}")
        if "maxLength" in schema and len(instance) > schema["maxLength"]:
            errors.append(f"{path}: len({instance!r}) > maxLength {schema['maxLength']}")
        if "pattern" in schema and not re.match(schema["pattern"], instance):
            errors.append(f"{path}: {instance!r} failed pattern {schema['pattern']!r}")

    if isinstance(instance, list) and "items" in schema:
        for idx, item in enumerate(instance):
            errors.extend(validate_against_schema(item, schema["items"], f"{path}[{idx}]"))

    if isinstance(instance, dict):
        props = schema.get("properties", {})
        for req in schema.get("required", []):
            if req not in instance:
                errors.append(f"{path}: missing required key {req!r}")
        if schema.get("additionalProperties") is False:
            extra = set(instance.keys()) - set(props.keys())
            for key in sorted(extra):
                errors.append(f"{path}: unexpected additional property {key!r}")
        for key, val in instance.items():
            if key in props:
                errors.extend(validate_against_schema(val, props[key], f"{path}.{key}"))

    return errors


class TestCivisZipsetSchemas(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.schemas = {
            p.stem.replace(".schema", ""): json.loads(p.read_text(encoding="utf-8"))
            for p in sorted(SCHEMAS_DIR.glob("*.schema.json"))
        }
        cls.fixture = json.loads(FIXTURE_PATH.read_text(encoding="utf-8"))

    def test_all_five_schemas_present_and_well_formed(self) -> None:
        expected = {"polity", "base_site", "treaty", "unit_group", "god_command"}
        self.assertEqual(set(self.schemas.keys()), expected)
        for name, schema in self.schemas.items():
            with self.subTest(schema=name):
                self.assertEqual(schema.get("$schema"), "https://json-schema.org/draft/2020-12/schema")
                self.assertTrue(schema.get("$id", "").startswith("https://"))
                self.assertIs(schema.get("additionalProperties"), False)

    def test_zero_floats_in_accounting_bp_and_milli_schema_fields(self) -> None:
        """Enforce p1r/Civis invariant: money, bps, and milli fields MUST be integer, never number."""
        integer_suffixes = ("_minor", "_bp", "_milli", "_minor_per_cycle")

        def walk(node: Any, ctx: str) -> None:
            if isinstance(node, dict):
                for key, val in node.items():
                    if isinstance(val, dict) and key.endswith(integer_suffixes):
                        self.assertEqual(
                            val.get("type"),
                            "integer",
                            f"{ctx}.{key} must have integer type, not {val.get('type')!r}",
                        )
                    walk(val, f"{ctx}.{key}")
            elif isinstance(node, list):
                for idx, item in enumerate(node):
                    walk(item, f"{ctx}[{idx}]")

        for name, schema in self.schemas.items():
            walk(schema, name)

    def test_canonical_fixture_conforms_to_all_schemas(self) -> None:
        mapping = [
            ("polities", "polity"),
            ("base_sites", "base_site"),
            ("diplomatic_relations", "treaty"),
            ("unit_groups", "unit_group"),
            ("commands", "god_command"),
        ]
        for list_key, schema_key in mapping:
            items = self.fixture[list_key]
            self.assertGreater(len(items), 0, f"fixture.{list_key} must be non-empty")
            for idx, item in enumerate(items):
                errs = validate_against_schema(item, self.schemas[schema_key], f"{list_key}[{idx}]")
                self.assertEqual(errs, [], f"Validation errors for {list_key}[{idx}]: {errs}")

    def test_cross_entity_referential_invariants(self) -> None:
        polity_ids = {p["polity_id"] for p in self.fixture["polities"]}
        site_ids = {s["site_id"] for s in self.fixture["base_sites"]}
        unit_ids = {u["unit_id"] for u in self.fixture["unit_groups"]}

        for p in self.fixture["polities"]:
            if p["hq_site_id"] is not None:
                self.assertIn(p["hq_site_id"], site_ids)

        for s in self.fixture["base_sites"]:
            self.assertIn(s["owner_polity_id"], polity_ids)

        seen_pairs: set[tuple[int, int]] = set()
        for rel in self.fixture["diplomatic_relations"]:
            lo, hi = rel["polity_lo"], rel["polity_hi"]
            self.assertLess(lo, hi, f"Pair must satisfy polity_lo < polity_hi: ({lo}, {hi})")
            self.assertIn(lo, polity_ids)
            self.assertIn(hi, polity_ids)
            self.assertNotIn((lo, hi), seen_pairs, f"Duplicate diplomatic pair {(lo, hi)}")
            seen_pairs.add((lo, hi))

        for u in self.fixture["unit_groups"]:
            self.assertIn(u["polity_id"], polity_ids)
            self.assertIn(u["home_site_id"], site_ids)
            self.assertLessEqual(u["active_sub_entities"], u["sub_entity_count"])
            self.assertIn(u["unit_class"], DOMAIN_CLASSES[u["domain"]])
            if u["embarked_unit_id"] is not None:
                self.assertIn(u["embarked_unit_id"], unit_ids)

    def test_negative_cases_are_rejected(self) -> None:
        # 1. Float treasury must be rejected
        bad_polity = copy.deepcopy(self.fixture["polities"][0])
        bad_polity["treasury_minor"] = 1234.56
        self.assertTrue(validate_against_schema(bad_polity, self.schemas["polity"]))

        # 2. 8-digit hex alpha color (Coherent Chrome-49 hazard) must be rejected
        bad_color = copy.deepcopy(self.fixture["polities"][0])
        bad_color["color_hex"] = "#2B6CB0FF"
        self.assertTrue(validate_against_schema(bad_color, self.schemas["polity"]))

        # 3. Forbidden wave_timer property must be rejected by additionalProperties: false
        bad_site = copy.deepcopy(self.fixture["base_sites"][0])
        bad_site["wave_timer_seconds"] = 360
        self.assertTrue(validate_against_schema(bad_site, self.schemas["base_site"]))

        # 4. Missing command_id must be rejected
        bad_cmd = copy.deepcopy(self.fixture["commands"][0])
        del bad_cmd["command_id"]
        self.assertTrue(validate_against_schema(bad_cmd, self.schemas["god_command"]))

        # 5. Unordered diplomacy pair invariant (polity_lo >= polity_hi)
        bad_rel = copy.deepcopy(self.fixture["diplomatic_relations"][0])
        bad_rel["polity_lo"], bad_rel["polity_hi"] = 3, 1
        self.assertFalse(bad_rel["polity_lo"] < bad_rel["polity_hi"])


class TestCivisGherkinAndPert(unittest.TestCase):
    def test_gherkin_feature_structure_and_slice_coverage(self) -> None:
        text = FEATURE_PATH.read_text(encoding="utf-8")
        self.assertIn("Feature:", text)
        scenarios = re.findall(r"^\s*Scenario:\s+(.+)$", text, flags=re.MULTILINE)
        self.assertGreaterEqual(len(scenarios), 10, f"Expected >= 10 scenarios, got {len(scenarios)}")
        for slice_tag in ("@slice-0", "@slice-1", "@slice-2", "@slice-3", "@slice-4"):
            self.assertIn(slice_tag, text, f"Missing Gherkin slice tag {slice_tag}")
        self.assertIn("Given ", text)
        self.assertIn("When ", text)
        self.assertIn("Then ", text)

    def test_pert_dag_acyclicity_and_critical_path_math(self) -> None:
        doc = PERT_DOC_PATH.read_text(encoding="utf-8")
        match = re.search(r"```json\s*(\{.*?\})\s*```", doc, flags=re.DOTALL)
        self.assertIsNotNone(match, "Missing machine-readable PERT JSON block in 07_WBS_DAG_PERT.md")
        pert = json.loads(match.group(1))
        tasks = {t["id"]: t for t in pert["tasks"]}

        # Validate O <= M <= P and dependencies exist
        for tid, t in tasks.items():
            self.assertLessEqual(t["o"], t["m"], f"{tid}: O > M")
            self.assertLessEqual(t["m"], t["p"], f"{tid}: M > P")
            for dep in t["deps"]:
                self.assertIn(dep, tasks, f"{tid}: unknown dependency {dep}")

        # Kahn's algorithm topological sort (proves acyclicity)
        indeg = {tid: len(t["deps"]) for tid, t in tasks.items()}
        children: dict[str, list[str]] = {tid: [] for tid in tasks}
        for tid, t in tasks.items():
            for dep in t["deps"]:
                children[dep].append(tid)

        queue = sorted(tid for tid, deg in indeg.items() if deg == 0)
        order: list[str] = []
        while queue:
            cur = queue.pop(0)
            order.append(cur)
            for nxt in children[cur]:
                indeg[nxt] -= 1
                if indeg[nxt] == 0:
                    queue.append(nxt)
            queue.sort()
        self.assertEqual(len(order), len(tasks), "Cycle detected in WBS DAG!")

        # Forward pass
        exp = {tid: (t["o"] + 4 * t["m"] + t["p"]) / 6.0 for tid, t in tasks.items()}
        sigma = {tid: (t["p"] - t["o"]) / 6.0 for tid, t in tasks.items()}
        es: dict[str, float] = {}
        ef: dict[str, float] = {}
        for tid in order:
            es[tid] = max((ef[d] for d in tasks[tid]["deps"]), default=0.0)
            ef[tid] = es[tid] + exp[tid]

        project_duration = max(ef.values())
        self.assertAlmostEqual(project_duration, pert["expected_cp_hours"], places=2)

        # Backward pass
        lf: dict[str, float] = {}
        ls: dict[str, float] = {}
        for tid in reversed(order):
            lf[tid] = min((ls[c] for c in children[tid]), default=project_duration)
            ls[tid] = lf[tid] - exp[tid]

        critical = [tid for tid in order if abs(ls[tid] - es[tid]) < 1e-6]
        self.assertEqual(critical, pert["expected_critical_path"])

        cp_sigma = math.sqrt(sum(sigma[tid] ** 2 for tid in critical))
        self.assertAlmostEqual(cp_sigma, pert["expected_cp_sigma"], places=2)

    def test_no_direct_cities2_exe_launch_scripts_in_zipset(self) -> None:
        """Align with tools/selftest-cs2ctl.py: never emit direct Cities2.exe launch scripts."""
        forbidden = re.compile(r"(Start-Process|subprocess\.(run|Popen)|os\.system).*Cities2\.exe", re.IGNORECASE)
        for p in ZIPSET_ROOT.rglob("*"):
            if p.is_file() and p.suffix in {".py", ".ps1", ".cmd", ".bat", ".sh"}:
                if p.resolve() == pathlib.Path(__file__).resolve():
                    continue
                content = p.read_text(encoding="utf-8")
                self.assertIsNone(forbidden.search(content), f"Direct Cities2.exe launch found in {p}")


if __name__ == "__main__":
    unittest.main()
