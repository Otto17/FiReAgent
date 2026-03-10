// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

// Этот файл используется Code Analysis для поддержки SuppressMessage
// атрибутов, которые применяются к этому проекту.
// Ограничения на уровне проекта либо не имеют цели, либо задаются
// конкретной целью и ограничиваются пространством имен, типом, элементом и т.д.

using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Crypto.EncryptFile(System.String,System.String,System.Byte[])")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Logging.WriteToLogFile(System.String)")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Crypto.EncryptAuthFile(System.String,System.String,System.Byte[],System.String,System.Security.Cryptography.X509Certificates.X509Certificate2)")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Crypto.DecryptAuthFile(System.String,System.Byte[])~System.String")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Crypto.GenerateAesKey~System.Byte[]")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Crypto.DecryptFile(System.String,System.Byte[])~System.String")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Crypto.GenerateIV~System.Byte[]")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Program.HandlePipeMode(System.String,System.String,System.String,System.String,System.String,System.String,System.String,System.String,System.String,System.String,System.Security.Cryptography.X509Certificates.X509Certificate2,System.String)")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Crypto.EncryptAuthContent(System.String,System.String,System.Byte[],System.String,System.Security.Cryptography.X509Certificates.X509Certificate2)")]
[assembly: SuppressMessage("Style", "IDE0063:Использовать простой оператор using", Justification = "<Ожидание>", Scope = "member", Target = "~M:ModuleCrypto.Program.HandleUpdateAuthMode(System.String,System.String,System.String,System.Security.Cryptography.X509Certificates.X509Certificate2)")]
