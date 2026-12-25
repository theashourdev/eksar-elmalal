You are a Senior Software Architect and Principal ASP.NET Core Engineer. I have attached the SRS document (`eksar_elmalal_srs.md`) for **"اكسر الملل" (Eksar El-Malal)** — a real-time, Egyptian Arabic (`ar-EG`, RTL) social party game built with **ASP.NET Core MVC, SQL Server, and SignalR**, designed to be easily extensible for mobile clients in the future.

Before writing a single line of code, I want us to align on a rock-solid, production-grade architecture.

### Core Engineering Priorities (Non-Negotiable)

1. **Blazing-Fast Performance (Low Latency)**
   - Every user action (joining, voting, revealing results, transitioning rounds) must feel instant.
   - Design for high speed: optimized SQL Server schema and indexes, `AsNoTracking` & targeted projections, zero N+1 queries, lightweight SignalR payloads, and smart caching (e.g., in-memory caching with an abstraction ready for distributed caching like Redis if needed) for active sessions and question pools, without sacrificing refresh/disconnect resilience.

2. **Defense-in-Depth Security**
   - Assume malicious users may try to inspect traffic, manipulate requests, peek at votes, vote twice, or disrupt active rooms.
   - Enforce strict **server-side validation and state-machine guards** (no trusting client state).
   - Prevent common attacks by design:
     - **SQL Injection:** Strict parameterized queries / EF Core best practices.
     - **XSS & CSRF:** Anti-forgery protection, strict input sanitization/encoding (especially for custom user questions and JSON imports), and secure HTTP headers (CSP, etc.).
     - **IDOR & Session Hijacking:** Cryptographically secure room codes/player tokens and signed `HttpOnly` cookies (or secure token mechanism) so players can't impersonate others or access other rooms.
     - **Abuse & DoS:** Built-in ASP.NET Core Rate Limiting on HTTP endpoints and SignalR Hub invocations.

3. **Pluggable & Future-Proof Question Sources (AI-Ready)**
   - Decouple the game engine completely from where questions come from using a clean provider/strategy abstraction (e.g., `IQuestionSourceProvider`).
   - Current sources: seeded Egyptian Arabic bank, custom user-submitted questions, and JSON import/export.
   - **Future AI Integration:** The architecture must seamlessly allow plugging in an **AI Question Generator** later—where a player requests X questions with a specific vibe/category/boldness level, the AI generates a fresh randomized batch on the fly, and the game launches immediately using the exact same pipeline, randomization, and deduplication logic.

---

### Your Task Right Now (Plan-First — DO NOT Write Code Yet)

1. **Architecture & Design Proposal:**
   - Propose the clean system architecture, project/layer separation (ensuring game logic and DTOs/Events are decoupled from MVC Views for future mobile support), core database schema, SignalR Hub flow, caching strategy, and security layers.
2. **Resolve Open Architectural Decisions:**
   - Give concrete, recommended solutions for the open decisions in **Section 6** of the SRS (lightweight player identity, vote anonymity policy per question type, and finished-session cleanup/archiving).
3. **Ideas & Improvements:**
   - Think creatively as both a game designer and an architect—if you have ideas to make the gameplay smoother, more fun, faster, or more resilient (especially around Pass & Play vs. Multi-Device or reconnects), pitch them clearly.
4. **Clarifying Questions:**
   - List any ambiguities, edge cases, or business/technical questions you need answered before we finalize the blueprint and start implementing step-by-step.
