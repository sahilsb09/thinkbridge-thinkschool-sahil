# Day 4 -- Task 1: CI with GitHub Actions + Required Status Check

## 1. What was the goal?

Every time code is pushed, GitHub should **build it and run all the tests
automatically**, and `main` should **refuse a merge when CI is red**.

Requirements from the task:

-   File: `.github/workflows/ci.yml`.
-   Runs on a **push to any branch** and on **PRs to `main`**.
-   Steps: checkout → set up .NET 10 → `dotnet restore` →
    `dotnet build --no-restore` → `dotnet test --no-build` with a TRX logger
    and `XPlat Code Coverage`.
-   Upload test results and coverage as **artifacts**.
-   **Fail the job** if any test fails or line coverage is **below 70%**.
-   Branch protection on `main`: a PR can't merge without green CI.

Result: 96 tests pass (43 unit, 19 API, 34 SQL Server integration), with
**90.5% line coverage**.

Green run: https://github.com/sahilsb09/thinkbridge-thinkschool-sahil/actions/runs/48473384811

## 2. Why this matters, in one line each

-   **CI** = "it works on my machine" is checked on a clean machine every time.
-   **Coverage gate** = untested code can't creep in without someone noticing.
-   **Required status check** = nobody (not even the repo owner) can merge red
    code into `main`. That is the "refuses to merge red CI" behaviour.

## 3. The pipeline, step by step

| Step | What it does | Why it's there |
|---|---|---|
| `on: push: branches: ['**']` | Runs on a push to any branch | Feedback on every push, not just on PRs |
| `on: pull_request: branches: [main]` | Runs on PRs into `main` | This is the run branch protection looks at |
| `runs-on: ubuntu-latest` | Fresh Linux machine | Has Docker, which Testcontainers needs |
| `working-directory: day-4/piece1` | All commands run in that folder | The repo has many projects; this points at the one solution |
| `actions/checkout@v4` | Downloads the repo onto the runner | The runner starts empty |
| `actions/setup-dotnet@v4` (10.0.x) | Installs the .NET 10 SDK | Projects target `net10.0` |
| `dotnet restore` | Downloads NuGet packages | Done once; later steps skip it |
| `dotnet build --no-restore -c Release` | Compiles | `--no-restore` = don't download again |
| `dotnet test --no-build -c Release ...` | Runs tests, writes `.trx` + coverage XML | `--no-build` = use the build from the step before |
| Merge coverage (ReportGenerator) | Combines 3 coverage files into 1 report | Each test project writes its own file |
| Upload artifacts (`if: always()`) | Saves `.trx` and the HTML report | Reports are uploaded **even when tests fail** |
| Publish report links | Writes links + coverage table on the run page | Reviewers find everything in one place |
| Enforce minimum coverage | Reads `Summary.json`, exits 1 if < 70 | The actual 70% gate |

## 4. What I learned (practical points)

### CI / workflow

1.  **`dotnet restore` needs exactly one project or solution in the folder.**
    The repo had no `.sln`, so I added `Quotes.slnx` in `day-4/piece1`.
    Without it: *"MSB1011: more than one project file"*.
2.  **`LogFileName=test-results.trx` overwrites itself** when the solution has
    3 test projects. Only one `.trx` survives. `LogFilePrefix=test-results`
    gives each project its own file.
3.  **`--collect:"XPlat Code Coverage"` only measures; it never fails the build.**
    The 70% check is a separate step that I had to write.
4.  **Coverage from several test projects must be merged.** The unit tests
    alone cover part of the code; the integration tests cover the rest.
    ReportGenerator merges them into one number.
5.  **`--no-build` must use the same configuration as the build.** Build is
    `Release`, so test is `Release` too, or it looks for DLLs that don't exist.
6.  **`if: always()`** runs a step even after an earlier step failed. Without
    it, a failed test run uploads nothing, just when you most need the report.
7.  **A step can read another step's output** with an `id`:
    `steps.upload-coverage.outputs.artifact-url` gave me the download link.
8.  **`$GITHUB_STEP_SUMMARY`**: anything written to this file shows up as
    Markdown on the run's summary page.
9.  **Test locally first.** I ran the exact CI commands on my machine before
    pushing; that's how I found the `.trx` overwrite bug.

### Branch protection

1.  **The branch pattern is the branch you merge *into*** (`main`), not the
    branch you push to (`master`). Protecting `master` would have blocked my own
    pushes.
2.  **A status check only appears in the settings list after it has run once.**
    Push the workflow first, then set up the rule.
3.  **"Require approvals" defaults to 1.** When working alone, that blocks
    every PR forever, because you can't approve your own PR. Set it to 0.
4.  **"Do not allow bypassing"** matters: without it, an admin sees a
    "merge anyway" button and the rule means nothing.
5.  **Prove the rule works:** break a test → PR goes red → merge blocked →
    fix → green → merge allowed. Screenshot both states.
6.  **A protected branch that doesn't exist protects nothing.** `main` had
    been deleted on GitHub. I recreated it from the last green commit:
    `git push origin ceea285:refs/heads/main`.

### Git habits

1.  **`git add .` adds everything**, including notes, stray `quote.json`
    files and a nested Git repo. Use `git add <path>` instead.
2.  **`git reset`** (no flags) un-stages everything and keeps the files.
3.  **"adding embedded git repository"** means a folder has its own `.git`.
    Git stores a pointer, not the files; clones get an empty folder.
4.  **A PR from `master` to `main` updates itself** when I push to `master`.
5.  Merging a PR into a side branch (`day-3-pr-base`) **does not change `main`**.

## 5. What would break this?

| If someone... | What happens | How to fix / avoid |
|---|---|---|
| Renames the job `build-and-test` | Branch protection waits forever for a check that never comes; **every PR is blocked** | Keep the name, or update the required check in Settings → Branches |
| Moves the project out of `day-4/piece1` | Restore fails: *"no project or solution file found"* | Update `working-directory` and the artifact paths |
| Adds a second `.sln`/`.slnx` to `day-4/piece1` | Restore fails: *"more than one project or solution file"* | Keep one solution, or name it: `dotnet restore Quotes.slnx` |
| Adds a new test project but not to `Quotes.slnx` | Its tests **silently never run** in CI | `dotnet sln Quotes.slnx add <path>` |
| Builds `Debug` but tests `Release` (or the reverse) | `--no-build` finds no DLLs → test step fails | Same `--configuration` on both |
| Removes `coverlet.collector` from a test project | No coverage file for it → coverage drops or the merge step finds nothing | Keep the package in every test project |
| Removes `if: always()` from the uploads | A red run uploads **no reports**, so you can't see why it failed | Keep `if: always()` on upload/summary steps |
| Writes lots of code without tests | Coverage falls below 70% → job fails | Add tests (that's the point of the gate) |
| Docker isn't available (e.g. `runs-on: windows-latest`) | Testcontainers can't start SQL Server → integration tests fail | Stay on `ubuntu-latest` |
| SQL Server image download is slow / Docker Hub limits | Run hits `timeout-minutes: 20` or fails pulling the image | Re-run; raise the timeout if it keeps happening |
| Changes `dotnet-version` to 8.0.x | Build fails: projects target `net10.0` | Match SDK to `TargetFramework` |
| Turns on "Require approvals" again (solo repo) | "Review required"; no PR can merge | Approvals = 0, or add a reviewer |
| Unticks "Do not allow bypassing" | Admin can merge red PRs; the rule is no longer enforced | Keep it ticked |
| Deletes `main` on GitHub | The rule protects nothing | Recreate `main`, the rule applies again |
| Makes the repo private on a free plan | Rule is saved but **not enforced** | Keep public, or use a paid plan |
| Copilot auto-fix on a deliberately red PR | Copilot may push its own "fix" commit | Turn auto-fix off for that PR, or be quick |
| Waits more than 90 days | Artifact download links stop working | The run page and coverage table stay; re-run if needed |
| Uses `git add .` in this repo | Notes, stray files and the nested `day-2` repo end up in a commit | `git add <path>`, then `git status` before committing |

## 6. How to check it still works

1.  Push to `master` → **Actions → CI** shows a green run.
2.  Run page shows the **Reports** table and the **coverage table**.
3.  Artifacts section lists `test-results` and `coverage-report`.
4.  Open a PR `master → main` with a broken test → merge button blocked.
5.  To test the coverage gate: set `COVERAGE_THRESHOLD: 95` → run fails at
    "Enforce minimum line coverage". Set it back to 70.

## 7. Quick questions to test myself

-   **Why `--no-restore` and `--no-build`?** Each step reuses the previous
    one's work: faster, and it tests exactly what was built.
-   **Why does coverage need its own step?** Coverlet collects numbers; it has
    no pass/fail rule.
-   **Why protect `main` and not `master`?** `main` is where PRs merge into;
    `master` is my working branch where I push directly.
-   **What makes the merge button disabled?** The required `build-and-test`
    check isn't green (failed or still running).
-   **Where's the coverage report?** The run's summary page (table) and the
    `coverage-report` artifact (full HTML; open `index.html`).
