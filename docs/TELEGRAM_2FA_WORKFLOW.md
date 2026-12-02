# 🤖 Telegram 2FA & Bot Architecture

This document explains how the Telegram verification system, bot service, and log redaction are designed and integrated within **AUB Digital Academy**.

---

## 1. ⚙️ Component Architecture

```text
┌─────────────────────────┐          ┌──────────────────────────┐
│   Telegram Bot Client   │ ◄──────► │  Telegram Bot API (HTTP) │
│     (@AUBLinkBot)       │          │ api.telegram.org/bot[... │
└─────────────────────────┘          └─────────────▲────────────┘
                                                   │
                         ┌─────────────────────────┴─────────────┐
                         │   TelegramHttpClientLogger (Redacted) │
                         └─────────────────────────┬─────────────┘
                                                   │
            ┌──────────────────────────┐           ┌─────────────┴────────────┐
            │     ITelegramService     │           │  TelegramPollingService  │
            │   (Outbound Messages)    │           │ (Background Long-Poll)   │
            │  - SendVerificationCode  │           │ - Private chats only     │
            │  - SendPasswordResetCode │           │ - /start link_<token>    │
            │  - SendGoogleSecurityOtp │           │ - /link <ID>             │
            └────────────▲─────────────┘           └─────────────┬────────────┘
                         │                                       │
            ┌────────────┴───────────────────────────────────────▼────────────┐
            │                     ApplicationDbContext                        │
            │ (AspNetUsers, TelegramVerificationRequests, TelegramLinkTokens) │
            └─────────────────────────────────────────────────────────────────┘
```

---

## 2. 🔑 Configuration & Secrets

The Telegram Bot token is resolved through configuration in `TelegramService.cs`:
1. `Telegram:BotToken` (`appsettings.json`, `.NET User Secrets`, or Docker `Telegram__BotToken`)
2. `TELEGRAM_BOT_TOKEN` (Environment variable / `.env`)

### Viewing / Setting Bot Secrets Locally
```powershell
# Set token in .NET User Secrets
dotnet user-secrets set "Telegram:BotToken" "<YOUR_TELEGRAM_BOT_TOKEN>" --project "AUBDigitalAcademy.csproj"

# List configured secrets
dotnet user-secrets list --project "AUBDigitalAcademy.csproj"

# Verify live bot connectivity (tokens are redacted in logs)
dotnet run -- --test-telegram-bot
```

---

## 3. 💬 Bot Commands Supported ([@AUBLinkBot](https://t.me/AUBLinkBot))

| Command | Usage | Behavior |
|---|---|---|
| **`/start`** | `/start` or `/start link_<token>` | Displays institutional introduction, or atomically claims a single-use SHA-256 `TelegramLinkToken` in a serializable DB transaction to bind `TelegramChatId` (private chats only, without overwriting existing bindings). |
| **`/link`** | `/link <UniversityID>` | Links the user's private Telegram `ChatId` to their University ID (`TelegramChatId`) if unlinked and eligible. |
| **`/status`** | `/status` | Shows the user's masked chat/connection status. |
| **`/help`** | `/help` | Explains available commands and IT support contact. |
| **`/about`** | `/about` | Overview of ACLEDA University of Business Digital Academy. |

---

## 4. ⏳ Life-Cycle of a Verification Request

1. **Trigger**:
   * **Registration (`/Account/Register`)**: Creates the student with `IsTelegramVerified = false` and `TelegramChatId = null`, sets a time-limited DataProtection `AUB_PendingVerification` cookie, and routes to `/Account/LinkTelegram`. No OTP is sent until a private Telegram chat is linked.
   * **Web / API / Google OAuth Login**: Enforces active status, lockout, and linked `TelegramChatId` before issuing an OTP challenge.
   * **Password Reset (`RST:`) & Google Link/Unlink Step-Up (`GLK:` / `GUL:`)**: Uses purpose-isolated prefixes in `TelegramVerificationRequests` so challenges cannot be cross-reused.
2. **Generation**:
   * A 6-digit code is created using `RandomNumberGenerator.GetInt32(100000, 1000000)`.
   * A record is inserted into `TelegramVerificationRequests`:
     * `ExpiresAt`: Set to 10 minutes from creation.
     * `MaxAttempts`: Set to 5 attempts.
     * `IsUsed`: `false`.
3. **Dispatch & Fail-Closed Delivery**:
   * `_telegramService` sends the formatted code strictly to the user's verified personal `TelegramChatId` (private chat).
   * If `TelegramChatId` is missing or the Telegram Bot API returns an error, OTP issuance fails closed (marks challenge used and aborts).
   * In local `Development` when no bot token is configured for login/registration simulation, OTP dispatch logs a non-secret simulation diagnostic (plaintext OTPs are never written to logs in any environment). Step-up Google security (`GLK:`/`GUL:`) and password reset (`RST:`) never fall back to simulation mode.
4. **Validation**:
   * Code verification uses constant-time comparison (`CryptographicOperations.FixedTimeEquals`) and atomic `ExecuteUpdateAsync` consumption.
   * Incorrect guesses increment `AttemptsCount` up to `MaxAttempts`.
   * On success, `IsUsed` becomes `true`, `user.IsTelegramVerified` becomes `true`, and the session/cookie/JWT/reset/step-up action completes.

---

## 5. 🛡️ Log Redaction & Private Chat Rules

* **HTTP Client & Exception Redaction**: `Program.cs` calls `.RemoveAllLoggers()` on the Telegram `HttpClient` and attaches `TelegramHttpClientLogger` (`IHttpClientAsyncLogger`). `TelegramLogSanitizer` and `RedactedTelegramException` scrub `bot<TOKEN>` URLs, JWTs, link tokens, and sensitive query parameters, while `MaskChatId` masks chat IDs in logs.
* **Private Chats vs. Supergroups**: `TelegramPollingService` rejects group chats and bot senders for `/link` and `/start link_` commands and deduplicates `UpdateId`s. Outbound student OTPs never pass `message_thread_id` to private positive numeric chat IDs.
