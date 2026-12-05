# 🏥 Healthcare ERP - Patient Mobile App

A scalable, feature-first Flutter mobile application for a tele-pharmacy and EHR platform. Built with **Clean Architecture** and **Cubit/BLoC** state management, and integrated with a .NET 9 REST backend. Fully bilingual: **English (LTR) and Arabic (RTL)**.

## 🏗️ Project Architecture & Folder Structure

![Mobile App Architecture](docs/mobile_architecture.jpeg)

Each feature is self-contained and has three layers: **Data**, **Domain**, and **Presentation**.

### Key Highlights
- **Architecture:** Clean Architecture (Data, Domain, Presentation layers per feature).
- **State Management:** Flutter Bloc / Cubit.
- **Dependency Injection:** GetIt.
- **Networking:** Dio and Retrofit, with typed `ApiResult` and centralized error handling.
- **Storage:** shared_preferences and flutter_secure_storage (session persistence).
- **Routing & Localization:** GoRouter and ARB localization (`en` / `ar`) with full RTL support.
- **UI:** Figma-matched design tokens, responsive sizing, shimmer loading states.

## ✅ Features

### Completed
| Feature | What it includes |
| :--- | :--- |
| **Splash & Theme** | Native splash (Android/iOS), animated splash screen, light theme (colors, dimensions, text styles) |
| **Language & Localization** | Choose-language screen, instant EN/AR switching with `LocaleCubit`, saved locale across launches |
| **Onboarding** | 3-step localized onboarding flow with RTL support and modular mockup widgets |
| **Authentication** | Login flow, and a 4-step patient registration (account, personal, clinical basics, emergency contact and review), validation helpers, field-level server error handling |
| **Main Layout** | Bottom navigation with `IndexedStack` and lazy tab loading |
| **Patient Profile & Clinical Summary** | Profile screen, clinical summary (allergies, chronic conditions, active medications, herbal prescriptions, surgeries), category details, and add / edit / delete of clinical items |

### 🚧 In Progress
- Pharmacists (search and filters)
- Chat and consultations
- Video consultation
- Prescriptions
- Payments

## 📱 Screenshots

### Splash
| Native splash | Animated splash |
| :---: | :---: |
| <img width="220" src="https://github.com/user-attachments/assets/2d62bbf2-c333-43f7-be63-5c0b7725da2e" /> | <img width="220" src="https://github.com/user-attachments/assets/e3db0ee6-c38b-4c7f-8200-a24f9e1e35b4" /> |

### Onboarding (EN / AR)
| Step | English (LTR) | Arabic (RTL) |
| :--- | :---: | :---: |
| Find Pharmacists | <img width="200" src="https://github.com/user-attachments/assets/5c5826bd-f0e0-48e2-a7b4-14b3e701a9d0" /> | <img width="200" src="https://github.com/user-attachments/assets/89aa608e-72e7-4a07-b9a2-1c725ba23c67" /> |
| Chat & Video Call | <img width="200" src="https://github.com/user-attachments/assets/20234a33-ecf9-4803-ae7b-7dc0fa6d0c3d" /> | <img width="200" src="https://github.com/user-attachments/assets/3d2b15cb-4609-4e61-bec4-a1cb537cb25b" /> |
| Prescription & Summary | <img width="200" src="https://github.com/user-attachments/assets/0b7039e2-3a07-4554-95b0-a8ff651b8e78" /> | <img width="200" src="https://github.com/user-attachments/assets/16ff51ed-65f1-4998-a636-ea9441a17bfa" /> |

### Login (AR / EN)
| Arabic (RTL) | English (LTR) |
| :---: | :---: |
| <img width="220" src="https://github.com/user-attachments/assets/3744f039-5921-431b-8692-5fb16cd13b3d" /> | <img width="220" src="https://github.com/user-attachments/assets/3c995f69-2f03-4b81-ad47-5e6087577a4e" /> |

### Registration (EN / AR)
| Page | English (LTR) | Arabic (RTL) |
| :--- | :---: | :---: |
| Account details | <img width="200" src="https://github.com/user-attachments/assets/74c8dbf8-9430-4cc0-ac32-be25c48d25df" /> | <img width="200" src="https://github.com/user-attachments/assets/5b4c498a-8ffe-45d1-bf97-b1740c21e448" /> |
| Personal details | <img width="200" src="https://github.com/user-attachments/assets/e130b38b-4d46-4473-a7ab-2a2a561198ad" /> | <img width="200" src="https://github.com/user-attachments/assets/7391a240-94c9-4ade-9f63-9c6ffae8f397" /> |
| Clinical basics | <img width="200" src="https://github.com/user-attachments/assets/3fe0e5b5-5ddd-4a27-99b9-ea857108fe9c" /> | <img width="200" src="https://github.com/user-attachments/assets/95c86686-2602-4c4f-96fd-4c988641e38a" /> |
| Emergency contact & review | <img width="200" src="https://github.com/user-attachments/assets/966fe690-f87b-4387-ada6-99b96df4b0cf" /> | <img width="200" src="https://github.com/user-attachments/assets/b42b501a-3db4-4d65-88ca-82961dedcd9d" /> |

### Patient Profile & Clinical Summary (EN / AR)
| Screen | English (LTR) | Arabic (RTL) |
| :--- | :---: | :---: |
| Clinical summary | <img width="200" src="https://github.com/user-attachments/assets/ce8ae390-69e1-43ba-9a3f-5688adf471d1" /> | <img width="200" src="https://github.com/user-attachments/assets/c70df787-9337-42ac-9653-cf291233253a" /> |
| Category details | <img width="200" src="https://github.com/user-attachments/assets/577c6e03-d7dd-400e-a04b-8f6ded37159b" /> | <img width="200" src="https://github.com/user-attachments/assets/ff797754-58ac-4e3e-82df-5ef6c14629a5" /> |
| Edit category | <img width="200" src="https://github.com/user-attachments/assets/28be11ca-bd2b-44c0-96fc-d2cbe9ce0fea" /> | <img width="200" src="https://github.com/user-attachments/assets/8c0be099-1954-4449-94fc-2e552c4867ff" /> |
