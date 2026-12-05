# Healthcare ERP Platform

An integrated digital healthcare platform designed to connect patients, consultants and doctors, reception teams, and healthcare administrators across mobile and web applications.

---

## What the Platform Does

The platform manages the full patient and clinical care journey in one connected system:

- **For Patients**: Browse consultants and specialists across disciplines, pick available calendar slots or book hospital appointments, complete payments, chat with consultants and share lab results or X-ray images, join video consultations, receive unified prescriptions (medications and/or herbal remedies), and keep a clear record of past visits, diagnoses, and prescriptions on the app.
- **For Consultants & Doctors**: Manage availability schedules and open calendar slots, review and approve booking requests, conduct real-time chats and video sessions, access patient clinical context, write and print structured prescriptions, monitor clinic/hospital visits through filtered dashboards, and explore aggregated, privacy-safe insights for operations and scientific research.
- **For Reception & Front Desk**: Register walk-in patients arriving at the hospital or medical center, record payment methods (`Cash`, `Card`, `POS`), manage queues while protecting confirmed online appointments, handle reschedules or swaps according to configured permissions, and keep patients informed of schedule updates.
- **For Administrators & Management**: Configure hospitals, medical centers, and departments, control operational permissions (such as whether reception can reschedule or swap appointments), oversee staff and specialists, and review visit reports and research analytics.

---

## Key Workflows

### 1. Multi-Specialty Consultations
- Patients view open calendar slots for specialists (such as herbal pharmacists, orthopedic doctors, and other medical specialties) and request a specific time.
- Once the consultant approves the request, the patient completes payment to confirm the booking.
- During the session, patients can send text messages as well as lab test and imaging attachments, join video calls, and receive a unified prescription covering medications, herbs, or both.

### 2. Hospital & Medical Center Appointments
- Supports both **online paid bookings** and **manual walk-in bookings** registered at reception with immediate payment method tracking (`Cash`, `Card`, `POS`).
- Protects confirmed/paid online appointment slots against arbitrary displacement by earlier walk-ins while maintaining a clear queue order.
- Enables rescheduling and appointment swaps with configurable reception permissions, automatic patient notifications, and full history tracking.

### 3. Clinical Visits, Prescriptions & Patient Records
- Doctors record visit findings and diagnoses, build and print prescriptions, and complete visits.
- Completed visit summaries—including date and time, hospital or center, doctor and specialty, diagnosis, and prescription—remain accessible to the patient on the app and feed into filtered dashboards and de-identified research analytics.

---

## Platform Components

- **Mobile App (`mobile/`)**: Flutter application built around patient and clinical care experiences, onboarding, profile/clinical summaries, consultations, chat, and real-time updates.
- **Web Portal (`web/`)**: Web interface for operational dashboards, reception and administrative workflows, and clinical management.
- **Backend & Services (`backend/`)**: Modular service layer and data store handling authentication, roles, scheduling, payments, real-time messaging, clinical records, and reporting.
- **Documentation (`docs/`)**: System architecture, database schemas and diagrams, API integration guide, and deployment instructions.

---

## Getting Started

1. **Configure Environment**: Copy `.env.example` to `.env` and set your environment values.
2. **Start Services**: Run `docker compose up --build -d` to launch the platform stack.
3. **Run Mobile App**: Inside `mobile/`, run `flutter pub get` and `flutter run`.
4. **Explore Documentation**: Check [`docs/Architecture.md`](./docs/Architecture.md) and [`docs/API_Integration_Guide.md`](./docs/API_Integration_Guide.md) for detailed guides.
