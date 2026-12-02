# 📚 AUB Digital Academy — Developer Documentation Hub

Welcome to the development team of **AUB Digital Academy**! This documentation hub contains the core architectural standards, coding principles, routing conventions, feature status, and roadmap tracking used across the project.

---

## 📑 Documentation Index

| Guide | Description |
|---|---|
| [1. Coding Principles & Clean Code](CODING_PRINCIPLES.md) | C# standards, SOLID principles, async/await rules, Dependency Injection practices, and security guidelines. |
| [2. Routing & URL Conventions](ROUTING_CONVENTIONS.md) | Standard URL structures, casing rules, role prefixes, query vs route parameters, and AJAX vs View routes. |
| [3. MVC Architecture Guide](MVC_ARCHITECTURE_GUIDE.md) | How Models, ViewModels, Services, Controllers, and Views interact; layer boundaries and responsibilities. |
| [4. Telegram 2FA & Bot Architecture](TELEGRAM_2FA_WORKFLOW.md) | Telegram bot integration, verification code lifecycles, linking (`/start link_`, `/link`), polling, and log redaction. |
| [5. Feature Status Matrix](FEATURE_STATUS.md) | Live role-by-role implementation status across Public/Auth, Admin, Teacher, TA, and Student portals. |
| [6. Development Roadmap](DEVELOPMENT_ROADMAP.md) | Prioritized task history (`P0`–`P4`) and completion evidence. |
| [7. Work Progress & Audit Summary](../WORK_PROGRESS.md) | Latest verified build, migration, and `xUnit` test status (`2026-12-03`). |
| [8. Product Specification Baseline](project.md) | Complete project features and requirements baseline. |
| [9. Historical Audit Reports](FULL_PROJECT_AUDIT.md) | Initial audit ([FULL_PROJECT_AUDIT.md](FULL_PROJECT_AUDIT.md)), security/test infra audit ([FINAL_SECURITY_TEST_INFRASTRUCTURE_AUDIT.md](FINAL_SECURITY_TEST_INFRASTRUCTURE_AUDIT.md)), and `TASK-P1-04` report ([FINAL_TASK_P1_04_SECURITY_AUDIT.md](../FINAL_TASK_P1_04_SECURITY_AUDIT.md)). |

---

## ⚡ Quick Architectural Mental Model

```text
Request ➔ Middleware (CORS / Rate Limiter / JWT SecurityStamp / Auth / Cookie)
        ➔ Controller (Route matching, Authorization & Model Validation)
        ➔ Service Layer (Focused domain & storage services)
        ➔ Data Layer / EF Core (ApplicationDbContext & SQL Server 2022)
        ➔ ViewModel Construction
        ➔ Razor View Rendering (Pre-rendered HTML sent to client)
```

---

## 🤝 Team Rules of Engagement

1. **Never query `ApplicationDbContext` directly inside Views**: Always query via the Controller/Service layer and pass data through strongly-typed ViewModels.
2. **Never expose Domain Entities directly to Views**: Use ViewModels (`Models/ViewModels/`) to protect sensitive domain properties and prevent over-posting vulnerabilities.
3. **One Controller, One Primary Constructor**: Always ensure Dependency Injection knows which constructor to call. Use `[ActivatorUtilitiesConstructor]` if test constructors exist.
4. **Always validate CSRF Tokens**: Include `@Html.AntiForgeryToken()` in forms and `[ValidateAntiForgeryToken]` on HTTP POST/PUT/DELETE actions.
5. **Keep Controllers Thin**: Controllers coordinate requests and responses. Business calculations, Telegram delivery, storage validation, and curriculum logic belong in `Services/`.
