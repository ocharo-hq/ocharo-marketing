"""The delivery gates: images carry their commit, every branch push runs and a check watches what it tests."""

import json
from pathlib import Path
import re
import unittest

import yaml

ROOT = Path(__file__).resolve().parents[3]
CODEBASE = ROOT / "engineering/codebase"
DEPLOYMENT = ROOT / "engineering/deployment"
WORKFLOW = yaml.safe_load((ROOT / ".github/workflows/publish-docker-image.yml").read_text())
SERVICES = yaml.safe_load((DEPLOYMENT / "deploy.yml").read_text())["services"]


class DeliveryTests(unittest.TestCase):
    def test_every_published_host_carries_the_commit(self):
        for dockerfile in DEPLOYMENT.rglob("Dockerfile*"):
            for stage in re.split(r"(?m)^FROM ", dockerfile.read_text()):
                project = re.search(r"dotnet publish (\S+\.csproj)", stage)
                if project is None:
                    continue
                with self.subTest(dockerfile.relative_to(DEPLOYMENT).as_posix()):
                    self.assertRegex(stage, r"(?m)^ARG VCS_REF\b")
                    source = next(CODEBASE.glob("*/" + project.group(1)))
                    props = (source.parents[1] / "Directory.Build.props").read_text()
                    self.assertRegex(props, r"<SourceRevisionId[^>]*>\$\(VCS_REF\)<")

    def test_every_branch_push_runs_the_workflow(self):
        # PyYAML reads the bare `on` key as True.
        self.assertEqual(["**"], WORKFLOW[True]["push"]["branches"])

    def test_an_edit_of_the_blog_page_script_or_its_test_runs_the_public_artifacts(self):
        blog = "engineering/codebase/ocharo-blog.backend-services/"
        checks = json.loads(WORKFLOW["jobs"]["delivery"]["with"]["backends"])
        paths = next(check["paths"] for check in checks if check["name"] == "Public artifacts")
        for file in ("OcharoBlog.Application/Blog/Site/Theme/publications.js", "tests/publications.test.mjs"):
            with self.subTest(file):
                self.assertIn(blog + file, paths)

    def test_marketing_is_the_audience_the_blog_asks_its_relay_token_for(self):
        audience = SERVICES["marketing"]["settings"]["keys"]["Identity:Resource:Uri"]
        self.assertEqual(SERVICES["blog"]["settings"]["keys"]["Blog:MarketingBaseUrl"], audience)


if __name__ == "__main__":
    unittest.main()
