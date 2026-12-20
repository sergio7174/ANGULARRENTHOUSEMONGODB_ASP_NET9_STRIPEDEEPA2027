<h1 align="center">RENTHOUSE — ANGULAR 18, ASP.NET Core 9 &amp; MONGODB</h1>
<h4 align="center">Full-stack house rental application with Angular 18 Signals &amp; Standalone Architecture, Stripe Checkout &amp; Webhooks, SEO Optimization, Security Hardening, Observability, Docker Compose, and GitHub Actions CI</h4>
<h4 align="center">Built with Angular 18, TypeScript, ASP.NET Core 9, Stripe, MONGODB,  OpenTelemetry, Pino, Docker, and Playwright</h4>

<p align="center">
  <a href="#-configuration--setup">Configuration &amp; Setup</a> •
  <a href="#-key-features">Key Features</a> •
  <a href="#-stripe-checkout--webhook-flow">Stripe Payments</a> •
  <a href="#-seo--metadata-architecture">SEO Optimization</a> •
  <a href="#-security-hardening--debugging">Security &amp; Debugging</a> •
  <a href="#-observability-logging--distributed-tracing">Observability</a> •
  <a href="#-docker--github-actions-ci">Docker &amp; CI</a> •
  <a href="#-technologies-used-">Technologies Used</a> •
  <a href="#-screenshots">Screenshots</a> •
  <a href="#-author">Author</a>
</p>

![Status project](https://img.shields.io/badge/STATUS-Active%20Development-GREEN?style=for-the-badge)

## 🔌 Technologies Used ✔️

![Angular](https://img.shields.io/badge/Angular%2018-DD0031?style=for-the-badge&logo=angular&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-007ACC?style=for-the-badge&logo=typescript&logoColor=white)
![ASP.NETCore9](https://img.shields.io/badge/ASP.NETCore9-E0234E?style=for-the-badge&logo=nestjs&logoColor=white)
![Node.js](https://img.shields.io/badge/Node.js-339933?style=for-the-badge&logo=nodedotjs&logoColor=white)
![MongoDb](https://img.shields.io/badge/MongoDb-47A248?style=for-the-badge&logo=mongodb&logoColor=white)
![Stripe](https://img.shields.io/badge/Stripe-008CDD?style=for-the-badge&logo=stripe&logoColor=white)
![Playwright](https://img.shields.io/badge/Playwright-2EAD33?style=for-the-badge&logo=playwright&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-2496ED?style=for-the-badge&logo=docker&logoColor=white)
![GitHub_Actions](https://img.shields.io/badge/GitHub%20Actions-2088FF?style=for-the-badge&logo=githubactions&logoColor=white)
![Bootstrap](https://img.shields.io/badge/Bootstrap-7952B3?style=for-the-badge&logo=bootstrap&logoColor=white)
![OpenTelemetry](https://img.shields.io/badge/OpenTelemetry-000000?style=for-the-badge&logo=opentelemetry&logoColor=white)
![Pino](https://img.shields.io/badge/Pino-92A500?style=for-the-badge&logo=node.js&logoColor=white)

---

## 🛠️ Tech Stack &amp; Architecture

## Tech Stack

- **Frontend:** Angular 18, TypeScript, RxJS, Angular Router, Reactive/Template Forms
- **Backend:** ASP.NET Core 9 Web API, Entity Framework Core 9, Npgsql (`houserent_pg`), JWT Bearer Authentication
- **Database:** MongoDb (`houserent_pg`) with SQL migrations (including `20261217_AddTenantUserId.sql`)
- **Payments:** Stripe Checkout (`Stripe.net`)
- **AI / Agent Layer:** `AgentService` with run history and approval gates

## Project Structure

```text
.
├── src/                                  # Angular 18 frontend application
│   ├── app/
│   │   ├── components/
│   │   ├── pages/
│   │   ├── services/
│   │   └── guards/
│   └── environments/
├── HouseRenting.Postgres.Api/            # ASP.NET Core 9 backend API
│   ├── Controllers/
│   │   ├── BookingsController.cs
│   │   ├── HousesController.cs
│   │   ├── MetricsController.cs
│   │   ├── PaymentsController.cs
│   │   └── UsersController.cs
│   ├── Data/
│   │   └── AppDbContext.cs
│   ├── Models/
│   │   └── Entities.cs
│   ├── Services/Agent/
│   │   └── AgentService.cs
│   ├── uploads/
│   ├── 20261217_AddTenantUserId.sql
│   └── Program.cs
└── .env

```
---

## 📸 Screenshots

📸
<br>
<img src="./SYSTEM IMAGES/ADMINDASHBOARD01.jpg" alt="project screenshot01" />
<img src="./SYSTEM IMAGES/ADMINDASHBOARD02.jpg" alt="project screenshot02" />
<img src="./SYSTEM IMAGES/ADMINDASHBOARD03.jpg" alt="project screenshot03" />
<img src="./SYSTEM IMAGES/ADMINDASHBOARD04.jpg" alt="project screenshot04" />
<img src="./SYSTEM IMAGES/MAINDASBOARD.jpg" alt="project screenshot05" />
<img src="./SYSTEM IMAGES/OWNERDASBOARD01.jpg" alt="project screenshot06" />
<img src="./SYSTEM IMAGES/OWNERDASBOARD02.jpg" alt="project screenshot07" />
<img src="./SYSTEM IMAGES/OWNERDASBOARD03.jpg" alt="project screenshot08" />
<img src="./SYSTEM IMAGES/OWNERDASBOARD04.jpg" alt="project screenshot09" />
<img src="./SYSTEM IMAGES/OWNERDASBOARD05.jpg" alt="project screenshot10" />
<img src="./SYSTEM IMAGES/OWNERDASBOARD06withagent.jpg" alt="project screenshot11" />
<img src="./SYSTEM IMAGES/TENANTDASBOARD01.jpg" alt="project screenshot12" />
<img src="./SYSTEM IMAGES/TENANTDASBOARD02.jpg" alt="project screenshot13" />
<img src="./SYSTEM IMAGES/TENTANTDASHBTRIPEPAGE.jpg" alt="project screenshot14" />
<img src="./SYSTEM IMAGES/TENTANTDASHBTRIPEPAYMENTCOMPLETE.jpg" alt="project screenshot15" />

<br>

---

## 🔑 Key Features

- **Role-Based Rental Workflows (Angular 18 Standalone + Signals)**: Support for Tenant, Owner, and Admin dashboards—browsing and filtering houses with `computed()` signals, managing bookings, submitting/updating maintenance requests, and administering accounts.
- **Stripe Checkout &amp; Idempotent Webhooks**: Creates Stripe Checkout sessions in NestJS from server-verified booking/house pricing, redirects via `CheckoutService.startCheckout()`, handles `/booking/success` and `/booking/cancel` standalone routes, verifies `stripe-signature` using raw request buffers, checks `session.payment_status === "paid"`, and prevents duplicate database writes on retries.
- **Dynamic Angular SEO &amp; Canonical Links (`SeoService`)**: Updates `<title>`, meta descriptions, keywords, OpenGraph/Twitter tags, and `<link rel="canonical">` dynamically across Tenant, Owner, and Admin standalone views as data loads.
- **Security Policy &amp; Validation**: Enforces NestJS `ValidationPipe` (`whitelist: true`, `forbidNonWhitelisted: true`) and Mongoose `ObjectId` checks across controllers, Helmet security headers, rate limiting (`@nestjs/throttler`), `HttpOnly` cookie / credentialed `HttpClient` interceptors, strict CORS origins, and log redaction for sensitive headers (`authorization`, `cookie`, `stripe-signature`).
- **Structured Logging, Distributed Tracing &amp; Debugging**: Combines `pino` + `pino-http` logs, `x-request-id` correlation across Angular and NestJS, OpenTelemetry `traceId`/`spanId` context injection, and local VS Code / terminal debugging workflows.
- **Containerized Local Run (`Docker Compose`) &amp; Automated CI (`GitHub Actions`)**: Runs Angular, NestJS, and MongoDB services cleanly via `docker compose up --build` and validates builds and tests on `push` and `pull_request` to `main`.

---

## 💳 Stripe Checkout &amp; Webhook Flow

1. **Create Session (`POST /api/payments/checkout-session`)**: NestJS validates the booking ID, verifies booking approval and tenant ownership in MongoDB, resolves the matching `House` document, computes `unit_amount` in cents, creates a Stripe Checkout Session with idempotency keys and `metadata: { bookingId }`, saves `stripeSessionId`, and returns `{ url, sessionId }`.
2. **Angular 18 Redirect &amp; Return Routes**: `CheckoutService` calls the NestJS endpoint and redirects the browser to Stripe Checkout, returning to `/booking/success?session_id={CHECKOUT_SESSION_ID}` or `/booking/cancel?booking_id=...` on `:4200`.
3. **Webhook Verification &amp; Idempotency (`POST /api/payments/webhook`)**: Enabled via `rawBody: true` in `NestFactory.create(AppModule, { rawBody: true })`, verifies `stripe-signature` using `STRIPE_WEBHOOK_SECRET`, confirms `session.payment_status === "paid"`, skips already-paid sessions idempotently, and updates MongoDB (`paymentStatus: "paid"`, `paymentstatus: "paid"`, `stripeSessionId`, `paidAt`).

For local webhook forwarding with Stripe CLI:

```powershell
stripe listen --events checkout.session.completed --forward-to localhost:3001/api/payments/webhook

```
---
```
🔍 SEO & Metadata Architecture

    SeoService (renthouseappsignals/src/app/services/se0/seo.service.ts): Uses Angular's Title, Meta, and DOCUMENT services to inject dynamic page titles, descriptions, keywords, OpenGraph (og:*) / Twitter Card tags, and canonical <link rel="canonical"> tags across Tenant, Owner, and Admin standalone components.

    Crawler Assets: Configured with public/robots.txt and public/sitemap.xml to guide search engine indexing for public listing routes while keeping authenticated dashboard routes clean.
```
---
```
🛡️ Security Hardening & Debugging

    ASP.Net Core 9 Bootstrap & Middleware (main.ts): Enables rawBody: true for Stripe webhook verification, registers helmet HTTP security headers, configures strict CORS with credentials support, applies global ValidationPipe DTO whitelisting, and mounts GlobalHttpExceptionFilter.

    Input & Query Validation: Validates MongoDB ObjectId parameters and request payloads via DTOs (class-validator / class-transformer), returning structured 400 responses with x-request-id on invalid inputs.

    Angular Credential & Correlation Interceptors: Attaches withCredentials: true and x-request-id headers on outgoing HTTP requests and routes client exceptions through GlobalErrorHandler.

    Secret Hygiene: All .env files are excluded via .gitignore; only .env.example with placeholder values is committed to version control.

    Local Debugging: Supports running NestJS with npx tsx --import ./instrumentation.ts src/main.ts (or npm run start:dev), Angular 18 with npx ng serve --port 4200, and inspecting live pino-http logs (method, url, statusCode, responseTime, x-request-id) alongside browser DevTools diagnostics.

```
---
```
📡 Observability (Logging & Distributed Tracing)

    pino & pino-http: Logs structured request/response details and service outcomes (info, warn, error) with pino-pretty in local development and automatic redaction of authorization, cookie, and stripe-signature.

    OpenTelemetry (instrumentation.ts): Preloads NodeSDK before NestJS startup to inject active traceId and spanId values into pino logs. Set OTEL_EXPORTER_OTLP_ENDPOINT when exporting traces to a local or remote OTLP collector.

```
---
```
⚙️ Configuration & Setup

    Copy .env.example to .env in backend/ and populate your local credentials:

Fragmento de código

# Server & Database
PORT=3001
MODE="DEVELOPMENT"
DATABASE_URL='postgresql://postgres:postgres@localhost:5432/houserent_pg'
JWT_SECRETKEY="replace_with_a_strong_random_secret"
CLIENT_URL="http://localhost:4200"
CORS_ORIGINS="http://localhost:4200"

# Stripe Payments
STRIPE_SECRET_KEY="sk_test_your_stripe_secret_key"
STRIPE_WEBHOOK_SECRET="whsec_your_webhook_secret"

# Observability (Logging & OpenTelemetry)
LOG_LEVEL="info"
OTEL_SERVICE_NAME="renthouse-ASP.NET.CORE9-backend"
# OTEL_EXPORTER_OTLP_ENDPOINT="http://localhost:4318"

```
---
```
Install dependencies and run locally:

PowerShell

# Backend (:5000 — ASp.net.core 9 & PostgresqL)
cd HouseRenting.Postgres.Api
donet build
dotnet run

# Frontend (:4200 — Angular 18)
cd ..\renthouseappsignals
npm install
npx ng serve --port 4200

```
---
```
Run Playwright E2E tests (with :3001 and :4200 running):

PowerShell

cd renthouseappsignals
npx playwright test

```
---
```
🐳 Docker & GitHub Actions CI

    Docker Compose: Builds and orchestrates the Angular 18 frontend (:4200), ASP.NET.Core 9 API (:5000), and MongoDB (:27017) containers with health checks and persistent MongoDB volumes (docker compose up --build).

    GitHub Actions CI: Runs automated dependency installation, Angular production build verification (ng build), .Net Core 9 build/lint checks, and Playwright E2E validation on every push and pull_request to main.
```
---
```
👨‍💻 Author

Sergio Guillermo Moncada Rivas - 2027

```
---
