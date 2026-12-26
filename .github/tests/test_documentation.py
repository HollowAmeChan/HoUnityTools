"""Validate repository routing and offline manual links using the release file filter."""

from importlib.util import module_from_spec, spec_from_file_location
import json
from pathlib import Path, PurePosixPath
import posixpath
import re
import subprocess
import unittest
from urllib.parse import unquote, urlsplit


ROOT = Path(__file__).resolve().parents[2]
SPEC = spec_from_file_location("build_release", ROOT / ".github/scripts/build_release.py")
release = module_from_spec(SPEC)
SPEC.loader.exec_module(release)


def destinations(text):
    # Literal examples and code spans do not create links.
    text = re.sub(r"(?ms)^\s*(```|~~~).*?^\s*\1\s*$", "", text)
    text = re.sub(r"`+[^`\n]+`+", "code", text)
    for match in re.finditer(r'\]\(([^)\n]+)\)|^\s*\[[^]]+\]:\s+(\S+)|(?:src|srcset|href)="([^"]+)"', text, re.M):
        yield next(value for value in match.groups() if value).strip().strip("<>")


def bad_links(page, files):
    text = (ROOT / page).read_text(encoding="utf-8-sig")
    for link in destinations(text):
        parsed = urlsplit(link)
        if parsed.scheme in ("https", "http", "mailto") or not parsed.path:
            continue
        target = posixpath.normpath(posixpath.join(posixpath.dirname(page), unquote(parsed.path)))
        if parsed.scheme or parsed.netloc or (target not in files and
                not any(path.startswith(target + "/") for path in files)):
            yield f"{page} -> {link}"


class DocumentationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.files = set(subprocess.check_output(
            ["git", "-C", str(ROOT), "ls-files", "-z", "--cached"]
        ).decode("utf-8").strip("\0").split("\0"))
        cls.packages = json.loads((ROOT / ".github/release-config.json").read_bytes())["packages"]

    def test_repository_entries_and_skills(self):
        pages = {"README.md", "AGENTS.md", "docs/README.md", "Documentation~/index.md"}
        skills = {s for s in self.files if s.startswith(".agents/skills/") and s.endswith("/SKILL.md")}
        self.assertTrue(skills)
        router = (ROOT / "AGENTS.md").read_text(encoding="utf-8")
        for skill in sorted(skills):
            name = PurePosixPath(skill).parent.name
            self.assertIn(skill, router)
            self.assertIn(str(PurePosixPath(skill).parent / "agents/openai.yaml"), self.files)
            content = (ROOT / skill).read_text(encoding="utf-8")
            header = re.match(r"\A---\n(.*?)\n---(?:\n|$)", content, re.S)
            self.assertIsNotNone(header, skill)
            self.assertRegex(header[1], r"(?m)^name: +['\"]?" + re.escape(name) + r"['\"]? *$")
            self.assertRegex(header[1], r"(?m)^description: +\S")
        pages.update(p for p in self.files if p.startswith(".agents/skills/") and p.endswith(".md"))
        pages.update(p for p in self.files if p.startswith("Documentation~/") and p.endswith(".md"))
        self.assertFalse(pages - self.files)
        self.assertEqual([e for p in sorted(pages) for e in bad_links(p, self.files)], [])

    def test_manual_survives_installer_filter(self):
        for entry in self.packages:
            prefix = "" if entry["path"] == "." else entry["path"] + "/"
            with self.subTest(module=entry["path"]):
                included = {p for p in self.files if p.startswith(prefix) and
                            not release.is_excluded(PurePosixPath(p[len(prefix):]))}
                self.assertIn(prefix + "Documentation~/index.md", included)
                self.assertNotIn(prefix + "AGENTS.md", included)
                self.assertFalse(any(p.startswith((prefix + "docs/", prefix + ".agents/")) for p in included))
                # Regressions in relative paths can be invisible when reading on GitHub.
                manuals = [p for p in included if p.startswith(prefix + "Documentation~/") and p.endswith(".md")]
                # A vendored README is pinned to its upstream revision. Check our fork entry instead.
                landing = "FORK.md" if prefix + "UPSTREAM.json" in self.files else "README.md"
                self.assertIn(prefix + landing, included)
                manuals.append(prefix + landing)
                self.assertEqual([e for p in sorted(manuals) for e in bad_links(p, included)], [])
