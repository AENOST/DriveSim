# DriveSim

**Klara teoriprovet. Bemästra körningen.**  
*Pass your theory test. Master driving.*

DriveSim is a Swedish driving-education platform for learners preparing for a category B driving licence. It combines theory practice, interactive traffic situations, personalised learning and progress tracking, with a separate 3D driving simulator under development.

[Open DriveSim](https://aenost.github.io/DriveSim/) · [Theory](https://aenost.github.io/DriveSim/apps/web/?view=theory) · [Simulator](https://aenost.github.io/DriveSim/apps/web/?view=simulator) · [Statistics](https://aenost.github.io/DriveSim/apps/web/?view=stats)

The web app is available in **Swedish and English**, works on desktop and mobile browsers, and requires no installation or account to start practising.

## Screenshots

<p align="center">
  <img src="docs/screenshots/current/dashboard.webp" alt="DriveSim desktop homepage with theory, simulator and statistics navigation" width="100%">
</p>

<p align="center"><em>Desktop dashboard — Swedish interface</em></p>

<table>
  <tr>
    <td width="50%" align="center"><strong>Theory dashboard</strong><br><img src="docs/screenshots/current/theory.webp" alt="Theory dashboard with all seven learning modes" width="100%"></td>
    <td width="50%" align="center"><strong>Timed practice test</strong><br><img src="docs/screenshots/current/practice-test.webp" alt="Practice test showing a question, time remaining and exam controls" width="100%"></td>
  </tr>
  <tr>
    <td align="center"><strong>Intersection Challenge</strong><br><img src="docs/screenshots/current/intersection.webp" alt="Interactive overhead traffic intersection and answer choices" width="100%"></td>
    <td align="center"><strong>Learning path</strong><br><img src="docs/screenshots/current/learning-path.webp" alt="Learning roadmap with five knowledge areas, locked levels and progress" width="100%"></td>
  </tr>
</table>

<details open>
<summary><strong>Mobile experience</strong></summary>
<p align="center">
  <img src="docs/screenshots/current/mobile-dashboard.webp" alt="DriveSim mobile dashboard with responsive layout and bottom navigation" width="280">
</p>
</details>

*Screenshots captured from the web application in guest mode (15 December 2026). The 3D simulator is not shown because it is a separate Unity project under development.*

## The platform

| Section | Purpose |
| --- | --- |
| **Hem / Home** | Start practising, discover the simulator and see your current level and daily streak. |
| **Teori / Theory** | Access all seven study modes, from short exercises to timed mock exams. |
| **Simulator** | Practise animated 2D traffic situations today. The separate Unity 3D simulator is in development. |
| **Statistik / Statistics** | Follow your learning progress, daily goals, XP, levels and strengths and weaknesses across the five theory areas. |
| **Profil / Profile & settings** | Manage your account, language, light/dark/system appearance and, when signed in, driving-school features. |

### Theory and interactive practice

| Mode | How it works |
| --- | --- |
| **Provläge / Practice test** | 65 questions, 50 minutes, a pass mark of 52. Review your result, incorrect answers and performance by knowledge area after finishing. |
| **Svagpunktsträning / Weak-spot training** | Adaptive exercises that prioritise weak topics and facts due for spaced repetition. |
| **Blixtprov / Lightning test** | 10 questions in 8 minutes, with immediate feedback. |
| **Din väg genom provet / Your path through the test** | A structured learning path through the five knowledge areas, with increasingly challenging levels and chapter tests. Passing a step unlocks the next. |
| **Korsningsutmaningen / Intersection Challenge** | Decide which road user may go first, then watch the correct passing order play out in an animated junction. |
| **Regelquiz / Rule Quiz** | Short questions on everyday traffic rules, such as parking, speed, tyres and driver responsibilities. |
| **Vägmärken / Road Signs** | Identify Swedish road signs and learn their meanings through explanations. |

The dedicated theory bank currently contains **314 original questions**, backed by a versioned rule catalog containing **344 rule facts**. The question and answer order can vary between attempts; questions are selected from a finite bank rather than generated live. Repetition is intentional in adaptive practice, and repeated questions across different exams remain possible.

The mock exam covers five knowledge areas:

- Fordonskännedom och manövrering — vehicle knowledge and manoeuvring
- Miljö — environment
- Trafiksäkerhet — road safety
- Trafikregler — traffic rules
- Personliga förutsättningar — personal factors

The practice-test format is inspired by the Swedish theory examination, but does not reproduce the official question bank or include extra unscored pilot questions. Its area distribution is a provisional design choice.

### Personalised learning

DriveSim uses a shared learner model to estimate proficiency per topic and schedule reviews of previously missed material.

- Adaptive selection and spaced repetition
- XP, levels, daily goals and streaks
- Learning-path completion and best scores
- Theory-test result history and knowledge-area breakdowns
- An estimated readiness for the mock exam once enough answers have been recorded

Readiness is a model-based estimate, not a guarantee of passing an official test. The difficulty model has not yet been calibrated against real learner outcomes.

### Accounts and driving schools

Guest learners can practise without signing in; progress is stored in the browser. The optional Supabase-backed account uses email sign-in and supports synchronising learning progress across devices.

For signed-in users, the platform also includes:

- Driving-school linking through an invitation code and explicit learner consent
- A teacher view showing shared learning progress and weak areas
- Teacher notes and practice assignments
- Learner–school messaging with unread indicators and reporting
- Access history, consent revocation and account deletion controls

Cloud features require a configured backend and appropriate account permissions. School-shared practice data is **self-reported**, because practice scoring still runs in the browser. Messages are not end-to-end encrypted.

## 3D driving simulator

The Unity project is a separate, developing part of DriveSim, intended to teach traffic decisions through simulated driving lessons rather than replace real driving instruction.

The current implementation includes a five-lesson course with sequential unlocking:

1. Rondellen — the roundabout
2. Rondell med tre avfarter — roundabout with three exits
3. Kvarteret — the block
4. Storgatan — urban traffic
5. Hela stan — a larger town and country-road environment

The simulator code includes traffic lights, pedestrian crossings, give-way and stop situations, speed-limit feedback, camera views, a speedometer, a minimap, instructor directions, fault explanations and end-of-lesson summaries. Simulation rules and scoring are separated from Unity rendering in the C# SimCore package.

**Development status:** the browser currently offers the 2D intersection trainer; there is no integrated playable Unity build on the website. The Unity project has an implemented simulation core and presentation code, but editor/device behaviour and mobile performance still need verification.

See the [Unity project documentation](apps/unity/README.md) for the latest implementation notes and known limitations.

## Run locally

### Web app

Clone the repository and serve the web directory with Python 3:

```bash
git clone https://github.com/AENOST/DriveSim.git
cd DriveSim
npm run serve
```

Open [http://localhost:8000](http://localhost:8000). No npm runtime dependencies or frontend framework are required.

The static web app is deployed through GitHub Pages; the root [index.html](index.html) redirects to `apps/web/`.

### Unity project

Open `apps/unity` in Unity Hub using the editor version recorded in [ProjectVersion.txt](apps/unity/ProjectSettings/ProjectVersion.txt). See the [Unity README](apps/unity/README.md) for scene generation and test commands.

### Backend

For a separate deployment, follow the [Supabase setup instructions](backend/supabase/README.md). Only public project configuration belongs in `apps/web/js/config.js`; never commit service-role credentials or other secrets.

## Technology and architecture

| Component | Technology |
| --- | --- |
| Web application | HTML, CSS, vanilla JavaScript, SVG traffic illustrations |
| Learning engine | Shared, dependency-free JavaScript packages |
| User accounts and cloud data | Supabase Auth, PostgreSQL, row-level security (RLS) |
| 3D simulation | Unity and C#, with a separate testable SimCore |
| Development and quality checks | Node.js, .NET 8, Python/Playwright, PostgreSQL and GitHub Actions |
| Web hosting | GitHub Pages |

### Repository layout

```text
apps/
  web/                 Browser application and dashboard
  unity/               Unity driving simulator and SimCore tests
packages/
  core/                Exam assembly, scoring, adaptive learning and progress
  question-bank/       Bilingual theory questions
  rule-catalog/        Sourced traffic-rule facts
  sim-contracts/       Shared track, lesson and simulation data contracts
backend/
  supabase/            Database migrations, access policies and tests
scripts/               Content generation and build utilities
tests/                 Content, logic and browser tests
docs/
  design/              Architecture, roadmap and design decisions
  review/              Content-review checklists
  agents/              Collaboration and development documentation
.github/               CI, security scanning and automated checks
```

## Development and quality checks

Use Node.js 18+ (CI uses Node.js 20):

```bash
npm test
npm run build:web
npm run build:bank-sql
node scripts/build-unity-facts.js
```

Regenerate the relevant bundles and seed files after changes to shared content. The web build also refreshes cache-version tags after JavaScript or CSS changes. The test suite checks the content, exam logic, learner model, sync, simulation contracts, translations and generated-file consistency.

For additional tests, see the [core package](packages/core/README.md), [Unity tests](apps/unity/README.md) and [database tests](backend/supabase/README.md). CI also runs browser tests, database checks, secret scanning and CodeQL analysis.

### Content contributions

- Add or update theory questions in [packages/question-bank](packages/question-bank/README.md).
- Maintain rule facts and source references in [packages/rule-catalog](packages/rule-catalog/README.md).
- Add standalone intersection, quiz and sign exercises in [apps/web/js/data.js](apps/web/js/data.js).
- Follow the [language guide](docs/adding-a-language.md) for translations.
- Submit changes through a pull request in line with the [repository collaboration guidelines](docs/agents/COLLABORATION.md).

## What's next

- Expand the question bank and review rule facts and question wording with human traffic-education expertise.
- Improve visual questions, scenario coverage and adaptive-learning calibration.
- Continue developing, testing and polishing the Unity driving course.
- Integrate the 3D simulator with the wider platform and prepare future iOS and Android releases.
- Improve account-backed assessment integrity and cross-device learning continuity.

The [architecture specifications](docs/design/00-overview.md) and [design decisions](docs/design/adr/README.md) provide the background to these goals; some describe the original design rather than the current implementation.

## Sources and educational disclaimer

The content draws on Swedish traffic legislation and sources from [Transportstyrelsen](https://www.transportstyrelsen.se/), [Trafikverket](https://www.trafikverket.se/) and [Polisen](https://polisen.se/). Dedicated theory-bank questions link to rule facts and their sources.

The published content is still awaiting human review; see the [question-bank review](docs/review/question-bank-review.md) and [rule-catalog review](docs/review/rule-catalog-review.md) for the outstanding work.

DriveSim is an independent educational project, not an official examination service or a replacement for supervised driving practice, a driving school or mandatory training. Always confirm current rules using the appropriate Swedish authorities.

Found an error or have an idea? [Open an issue](https://github.com/AENOST/DriveSim/issues).
