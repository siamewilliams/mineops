# ⛏️ MineOps — Offline-First Mining Operations Management System

A production-grade **offline-first operations platform** built with **.NET 8, ASP.NET Core, Entity Framework Core, SQLite, and MySQL**. Designed for remote mining sites where network connectivity cannot be relied upon — data is captured locally on SQLite and synchronized to a central MySQL database via a queue-based sync engine.

![.NET](https://img.shields.io/badge/.NET-8.0-purple?style=flat-square&logo=dotnet)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-8.0-blueviolet?style=flat-square&logo=dotnet)
![SQLite](https://img.shields.io/badge/SQLite-3-blue?style=flat-square&logo=sqlite)
![MySQL](https://img.shields.io/badge/MySQL-8-blue?style=flat-square&logo=mysql)
![License](https://img.shields.io/badge/license-MIT-blue?style=flat-square)

---

## 📸 Screenshots

> **Add your screenshots here** — take these from your running app:
>
> | Screen | What to capture |
> |---|---|
> | Login page | `https://localhost:5001/Account/Login` |
> | Admin dashboard | After logging in — KPI cards + charts |
> | Equipment list | Sidebar → Equipment |
> | Equipment form | Sidebar → Equipment → New |
> | Production records | Sidebar → Production |
> | Incident form | Sidebar → Incidents |
> | Reports page | Sidebar → Reports |
> | Audit log | Sidebar → Audit Log (as admin) |
> | Sync status | Sidebar → Sync Status |

Suggested folder structure: `docs/screenshots/`

```markdown
![Login](docs/screenshots/login.png)
![Dashboard](docs/screenshots/dashboard.png)
![Equipment](docs/screenshots/equipment.png)
![Reports](docs/screenshots/reports.png)
![Sync](docs/screenshots/sync.png)
```

---

## ✨ Features

### Operations Modules
- 🚛 **Equipment Management** — trucks, drills, excavators with status, service scheduling, operating hours
- 📊 **Production Records** — tonnes mined, ore grade, target variance, shift tracking
- ⚠️ **Safety Incidents** — severity levels, resolution workflow, photo attachments
- 🔧 **Maintenance Logs** — preventive, breakdown, inspection with cost tracking
- 👷 **Employee Management** — operators, supervisors, engineers with department roles

### Enterprise Features
- 🔐 **ASP.NET Core Identity** — 5 roles (Admin, Supervisor, Operator, SafetyOfficer, Viewer)
- 🛡️ **Policy-based authorization** — `[Authorize(Policy = "SupervisorUp")]`
- 📜 **Automated audit trail** — EF Core interceptor captures before/after JSON of every change
- 🔄 **Soft deletes** — query filters exclude deleted records while preserving history
- ⚡ **Optimistic concurrency** — `RowVersion` prevents lost updates
- ✅ **FluentValidation** — rich, declarative validation rules
- 📝 **Structured logging** — Serilog with file + console sinks, daily rolling
- 📈 **Interactive dashboards** — Chart.js line + donut charts from SQL aggregations
- 📤 **CSV exports** — equipment register, production report, incident report (CsvHelper)
- 🏥 **Health checks** — `/health` endpoint for Docker/K8s readiness

### Offline-First Architecture
- 💾 **SQLite local database** — full application functionality without internet
- ☁️ **MySQL remote database** — central data warehouse at HQ
- 🔄 **Queue-based sync engine** — records changes and replays them to remote
- 🔁 **Retry with backoff** — failed syncs retry with attempt tracking
- 🚦 **Connectivity detection** — live indicator shows online/offline status
- 📊 **Sync dashboard** — view pending, completed, and failed sync items

---

## 🏗️ Architecture

```
┌─────────────────────────────────────────────────────────────┐
│                    MINE SITE (Offline-Capable)              │
│  ┌─────────────────────────────────────────────────────┐   │
│  │         ASP.NET Core MVC Application                │   │
│  │  ┌──────────────┐  ┌──────────────┐  ┌──────────┐  │   │
│  │  │ Controllers  │  │  Services    │  │  Views   │  │   │
│  │  └──────┬───────┘  └──────┬───────┘  └──────────┘  │   │
│  │         │                 │                          │   │
│  │         ▼                 ▼                          │   │
│  │  ┌──────────────────────────────────────────────┐   │   │
│  │  │   EF Core with Interceptors                  │   │   │
│  │  │   ├─ AuditInterceptor (before/after JSON)   │   │   │
│  │  │   └─ SoftDeleteInterceptor (IsDeleted flag) │   │   │
│  │  └──────────────────────────────────────────────┘   │   │
│  │         │                                            │   │
│  │         ▼                                            │   │
│  │  ┌──────────────────────────┐                        │   │
│  │  │  SQLite (mineops.db)     │◄── Local, fast, always │   │
│  │  │  + SyncQueue table       │    available            │   │
│  │  └──────────┬───────────────┘                        │   │
│  └─────────────┼────────────────────────────────────────┘   │
└────────────────┼────────────────────────────────────────────┘
                 │
                 │ Background Sync Worker
                 │ (every 60 seconds)
                 │ - Reads SyncQueue
                 │ - Batches up to 50 items
                 │ - Pushes to remote
                 │ - Marks synced
                 │
                 │ HTTPS (when available)
                 ▼
┌─────────────────────────────────────────────────────────────┐
│                    HQ (Always Online)                       │
│  ┌─────────────────────────────────────────────────────┐   │
│  │              MySQL (mineops_hq)                     │   │
│  │  ├─ Equipment                                       │   │
│  │  ├─ ProductionRecords                               │   │
│  │  ├─ Incidents                                       │   │
│  │  ├─ Employees                                       │   │
│  │  └─ MaintenanceLogs                                 │   │
│  └─────────────────────────────────────────────────────┘   │
│                                                             │
│  Uses: Pomelo.EntityFrameworkCore.MySql                     │
└─────────────────────────────────────────────────────────────┘
```

---

## 🧰 Tech Stack

| Layer | Technology |
|---|---|
| **Framework** | .NET 8, ASP.NET Core MVC |
| **ORM** | Entity Framework Core 8 |
| **Databases** | SQLite (local) + MySQL (remote) |
| **Authentication** | ASP.NET Core Identity (BCrypt) |
| **Validation** | FluentValidation |
| **Logging** | Serilog (file + console) |
| **UI** | Razor Views + Bootstrap 5 + Chart.js |
| **CSV Export** | CsvHelper |
| **Background Jobs** | `IHostedService` |
| **Health Checks** | ASP.NET Core HealthChecks |

---

## 🚀 Quick Start

### Prerequisites
- **.NET 8 SDK** — [download](https://dotnet.microsoft.com/download)
- **MySQL 8** — optional, only needed for sync testing
- **Git**

### 1. Clone and restore

```bash
git clone https://github.com/siamewilliams/mineops.git
cd mineops/MineOps.Web
dotnet restore
```

### 2. Configure databases

Edit `appsettings.json`:

```json
{
  "ConnectionStrings": {
    "LocalDb": "Data Source=mineops_local.db",
    "RemoteDb": "Server=localhost;Port=3306;Database=mineops_hq;User=root;Password=;"
  }
}
```

### 3. Run

From `MineOps.Web`:

```bash
dotnet run
```

The app will:
- Create `mineops_local.db` (SQLite) in the project folder
- Create all tables via `EnsureCreated()`
- Seed 5 demo users + sample equipment and employees
- Start on the URLs shown in the console (typically `https://localhost:5001`)

## Run & .NET Commands

Run these from the repository root unless noted.

```bash
# Restore dependencies
dotnet restore MineOps.slnx

# Build the solution
dotnet build MineOps.slnx

# Run tests
dotnet test MineOps.slnx

# Run the web app (from repo root)
dotnet run --project MineOps.Web/MineOps.Web.csproj

# Run with hot reload (from repo root)
dotnet watch --project MineOps.Web/MineOps.Web.csproj run

# Publish a Release build
dotnet publish MineOps.Web/MineOps.Web.csproj -c Release -o ./publish

# Trust the local HTTPS dev certificate (one-time, if needed)
dotnet dev-certs https --trust
```

---

## 🔑 Default Users

| Email | Password | Role | Access |
|---|---|---|---|
| `admin@mineops.local` | `Admin@123` | Admin | Everything |
| `supervisor@mineops.local` | `Supervisor@123` | Supervisor | Ops + Reports + Audit |
| `operator@mineops.local` | `Operator@123` | Operator | Ops only (no delete) |
| `safety@mineops.local` | `Safety@123` | SafetyOfficer | View + incidents |
| `viewer@mineops.local` | `Viewer@123` | Viewer | Read-only |

**⚠️ Change these in production.**

---

## 🎯 Try the Offline-First Flow

1. **Open the app** at https://localhost:5001
2. **Login as `operator@mineops.local`** / `Operator@123`
3. **Disconnect your WiFi/Ethernet** (simulate mine site offline)
4. **Add equipment** — Sidebar → Equipment → New → save
5. **Log production** — Sidebar → Production → New
6. **Report incident** — Sidebar → Incidents → Report
7. Notice the **"Pending"** badge in the header grows with each save
8. **Reconnect your WiFi**
9. Wait 60 seconds (background sync), or click **Sync Status → Sync Now**
10. Watch pending items flip to **"Completed"**
11. **Verify in phpMyAdmin** — records are now in MySQL

---

## 🔧 Key Implementation Patterns

### EF Core Audit Interceptor

```csharp
public class AuditInterceptor : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        // Captures: user, IP, action, entity, before/after JSON
        // Writes to AuditLogEntry table automatically
        // Every DbContext save is audited
    }
}
```

### Soft Delete Query Filter

```csharp
modelBuilder.Entity<Equipment>().HasQueryFilter(e => !e.IsDeleted);
```

Deleted records vanish from all queries but stay in DB for compliance.

### Sync Queue Pattern

```csharp
// On every create/update:
_db.SyncQueue.Add(new SyncQueueItem {
    EntityType = "Equipment",
    EntityId = equipment.Id,
    Operation = "Create",
    Payload = JsonSerializer.Serialize(equipment)
});
```

Background worker picks up the queue and pushes to remote MySQL.

---

## 🐳 Docker

```bash
docker build -t mineops:latest .
docker run -p 8080:8080 -p 8081:8081 mineops:latest
```

---

## 📊 Roadmap

- [ ] Real-time sync via SignalR
- [ ] Mobile app (React Native)
- [ ] Power BI integration
- [ ] Predictive maintenance with ML.NET
- [ ] Incident photo OCR processing
- [ ] Multi-site federation

---

## 📄 License

MIT — see [LICENSE](LICENSE)

---

## 👤 Author

**William Siame**
Software Engineer | Zambia
📧 siamewilliam10@gmail.com
🌐 [simztech.site](https://simztech.site)
🐙 [github.com/siamewilliams](https://github.com/siamewilliams)