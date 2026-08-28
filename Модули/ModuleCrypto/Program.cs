// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Reflection;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;

// Статический импорт классов Crypto и MqttID (позволяет использовать все статические методы класса в текущем файле, без указания имени класса)
using static ModuleCrypto.Crypto;
using static ModuleCrypto.MqttID;
using static ModuleCrypto.SystemInfo;

namespace ModuleCrypto
{
    internal class Program
    {
        private const string CurrentVersion = "28.08.26"; // Текущая версия ModuleCrypto в формате "дд.мм.гг"

        internal static void Main(string[] args)
        {
            // Показывает версию ModuleCrypto
            if (args.Length >= 1 && string.Equals(args[0], "--version", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"Версия \"ModuleCrypto\": {CurrentVersion}");
                return;
            }

            try
            {
                // Получает значение BaseTime из реестра и переводит в HEX
                string regPath = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters";
                object baseTimeObj = Registry.LocalMachine.OpenSubKey(regPath)?.GetValue("BaseTime");
                if (baseTimeObj == null)
                {
                    Logging.WriteToLogFile("Не удалось получить данные из реестра.");
                    return;
                }
                string baseTimeHex = Convert.ToInt32(baseTimeObj).ToString("x8");

                // Проверка аргументов командной строки
                if (args.Length < 2)   // Минимум 2 аргумента
                {
                    Console.WriteLine("Модуль работает только в составе программы!");
                    Logging.WriteToLogFile("Модуль работает только в составе программы!");
                    return;
                }

                // Проверка первого аргумента (BaseTime) из реестр
                string baseTimeArg = args[0].Trim().ToLower();
                if (!baseTimeArg.Equals(baseTimeHex, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Неверные данные в аргументе!");
                    Logging.WriteToLogFile("Неверные данные в аргументе!");
                    return;
                }

                // Проверка второго аргумента (режим работы "full" - все данные или "half" - только URL и сертификаты)
                string mode = args[1].Trim().ToLower();
                if (mode != "full" && mode != "half" && mode != "update_auth" && mode != "sysinfo")
                {
                    Console.WriteLine("Неверный режим работы.");
                    Logging.WriteToLogFile("Неверный режим работы.");
                    return;
                }

                // Определение режима работы через именованный канал
                bool pipeMode = args.Any(arg => arg == "--pipe");
                string pipeName = "FiReMQ_Crypto_Pipe";
                foreach (var arg in args)
                {
                    if (arg.StartsWith("--pipename="))
                    {
                        pipeName = arg.Substring("--pipename=".Length);
                        break;
                    }
                }

                // Режим "sysinfo": лёгкая проверка без обращения к сертификатам и авторизации для повторного определения IP-адреса при разрыве и восстановлении соединения
                if (mode == "sysinfo")
                {
                    if (pipeMode)
                    {
                        HandleSysInfoMode(pipeName);
                    }
                    else
                    {
                        Console.WriteLine("Режим 'sysinfo' работает только через именованный канал (--pipe).");
                    }
                    return;
                }

                // Определение путей к конфигурационным файлам
                string executablePath = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string configFolder = Path.Combine(executablePath, "config");
                string certFolder = Path.Combine(executablePath, "cert");

                // Пути к PEM-файлам сертификатов
                string clientCertPem = Path.Combine(certFolder, "client-cert.pem");
                string clientKeyPem = Path.Combine(certFolder, "client-key.pem");
                string caCertPem = Path.Combine(certFolder, "server-cacert.pem");
                string clientCertEnc = Path.Combine(certFolder, "client-cert.enc");
                string clientKeyEnc = Path.Combine(certFolder, "client-key.enc");
                string caCertEnc = Path.Combine(certFolder, "server-cacert.enc");

                // Пути к зашифрованным ключам
                string aesKeyEnc = Path.Combine(configFolder, "aeskey.enc");
                string authAesKeyEnc = Path.Combine(configFolder, "auth_aeskey.enc");

                // Пути к конфигу "auth.txt" и его зашифрованной версии "auth.enc"
                string authFilePath = Path.Combine(configFolder, "auth.txt");
                string encryptedAuthFilePath = Path.Combine(configFolder, "auth.enc");

                // Поиск сертификата в хранилище Windows (для шифрования)
                X509Store store = new(StoreName.My, StoreLocation.LocalMachine);
                store.Open(OpenFlags.ReadOnly);
                X509Certificate2Collection certificates = store.Certificates.Find(
                    X509FindType.FindBySubjectName, "CryptoAgent", false);

                if (certificates.Count == 0)
                {
                    Logging.WriteToLogFile("Сертификат с CN 'CryptoAgent' не найден.");
                    if (pipeMode)
                    {
                        SendPipeStatus(pipeName, "CERT_NOT_FOUND");
                    }
                    return;
                }

                X509Certificate2 cert = certificates[0];
                store.Close();

                // "Прогрев" криптографических провайдеров Windows (первое обращение к RSA на холодном старте Windows 8.1 может занять около 20 секунд)
                try
                {
                    // Получение приватного ключа инициализирует криптографические провайдеры
                    using RSA rsa = cert.GetRSAPrivateKey();
                    // Выполняет минимальную операцию для полной инициализации провайдера
                    if (rsa != null)
                    {
                        byte[] testData = new byte[32];
                        try
                        {
                            // Попытка подписи инициализирует все внутренние структуры
                            rsa.SignData(testData, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                        }
                        catch
                        {
                            // Игнорирование ошибок - главное, что бы провайдер загрузился
                        }
                    }
                }
                catch (Exception)
                {
                    //Logging.WriteToLogFile($"[DEBUG] Ошибка прогрева криптографии: {ex.Message} (продолжение работы)");
                }

                // Обработка режима обновления MQTT-авторизации
                if (mode == "update_auth" && pipeMode)
                {
                    HandleUpdateAuthMode(pipeName, encryptedAuthFilePath, authAesKeyEnc, aesKeyEnc, cert);
                    return;
                }

                // Проверяет наличие незашифрованных PEM-файлов
                bool plainFilesExist = File.Exists(clientCertPem) && File.Exists(clientKeyPem) && File.Exists(caCertPem);

                // Проверяет наличие зашифрованных файлов
                bool encryptedFilesExist = File.Exists(aesKeyEnc) && File.Exists(clientCertEnc) && File.Exists(clientKeyEnc) && File.Exists(caCertEnc);

                // Шифрование PEM-файлов при их наличии
                if (plainFilesExist)
                {
                    HandleNormalMode(clientCertPem, clientKeyPem, caCertPem, aesKeyEnc, clientCertEnc, clientKeyEnc, caCertEnc, cert);
                    encryptedFilesExist = true;
                }

                // Переменные для хранения данных из конфига "auth.txt"
                string serverURL = null;
                string portMQTT = "8783";
                string loginMQTT = null;
                string passwordMQTT = null;
                string portQUIC = "4242";
                byte[] aesKey = null;

                // Если существует "auth.txt", использует его и перезаписывает "auth.enc"
                if (File.Exists(authFilePath))
                {
                    Console.WriteLine("Обнаружен новый файл конфига 'auth.txt'.");
                    Logging.WriteToLogFile("Обнаружен новый файл конфига 'auth.txt'.");
                    string[] lines = File.ReadAllLines(authFilePath);
                    ParseAuthContent(string.Join("\n", lines), out serverURL, out portMQTT, out loginMQTT, out passwordMQTT, out portQUIC);

                    if (string.IsNullOrEmpty(serverURL) || string.IsNullOrEmpty(portMQTT) || string.IsNullOrEmpty(loginMQTT) || string.IsNullOrEmpty(passwordMQTT))
                    {
                        Console.WriteLine("Заполните все поля в файле 'auth.txt'.");
                        Logging.WriteToLogFile("Заполните все поля в файле 'auth.txt'.");
                        return;
                    }

                    // Шифрует "auth.txt" и перезаписывает старый "auth.enc"
                    aesKey = GenerateAesKey();
                    EncryptAuthFile(authFilePath, encryptedAuthFilePath, aesKey, Path.Combine(configFolder, "auth_aeskey.enc"), cert);
                    Console.WriteLine("Файл 'auth.txt' зашифрован и сохранён.");
                    Logging.WriteToLogFile("Файл 'auth.txt' зашифрован и сохранён.");

                    // Удаляет "auth.txt"
                    if (File.Exists(authFilePath))
                    {
                        try
                        {
                            File.Delete(authFilePath);
                        }
                        catch (Exception ex)
                        {
                            Logging.WriteToLogFile($"Не удалось удалить файл 'auth.txt': {ex.Message}");
                        }
                    }
                }
                else if (File.Exists(encryptedAuthFilePath))
                {
                    // Если есть только "auth.enc"
                    if (!File.Exists(authAesKeyEnc))
                    {
                        Console.WriteLine("Файл 'auth_aeskey.enc' отсутствует. Конфигурация повреждена.");
                        Console.WriteLine("Удалите файл 'auth.enc' и создайте новый 'auth.txt' через запуск программы.");
                        Logging.WriteToLogFile("Файл 'auth_aeskey.enc' отсутствует. Конфигурация повреждена.");
                        Logging.WriteToLogFile("Удалите файл 'auth.enc' и создайте новый 'auth.txt' через запуск программы.");

                        try
                        {
                            File.Delete(encryptedAuthFilePath);
                        }
                        catch (Exception ex)
                        {
                            Logging.WriteToLogFile($"Ошибка удаления 'auth.enc': {ex.Message}");
                        }

                        // Создаёт новый, пустой "auth.txt" для пересоздания конфига
                        File.WriteAllText(authFilePath,
                            "# IP-адрес или домен сервера FiReMQ (TCP)\n" +
                            "ServerURL=\n\n" +
                            "# TCP порт MQTT брокера (mTLS)\n" +
                            "PortMQTT=8783\n\n" +
                            "# Логин для подключения к MQTT брокеру\n" +
                            "LoginMQTT=\n\n" +
                            "# Пароль для подключения к MQTT брокеру\n" +
                            "PasswordMQTT=\n\n" +
                            "# UDP порт для подключения к QUIC-серверу (mTLS)\n" +
                            "PortQUIC=4242"
                        );

                        Console.WriteLine("Создан новый файл 'auth.txt'. Заполните его и перезапустите программу.");
                        Logging.WriteToLogFile("Создан новый файл 'auth.txt'. Заполните его и перезапустите программу.");
                        return;
                    }
                    else
                    {
                        try
                        {
                            aesKey = DecryptAesKey(authAesKeyEnc, cert);
                        }
                        catch
                        {
                            // Если ключ не подходит, удаляет оба файла
                            File.Delete(encryptedAuthFilePath);
                            File.Delete(authAesKeyEnc);
                            Logging.WriteToLogFile("Обнаружена несовместимость ключей. Конфиги сброшены.");
                            if (pipeMode)
                            {
                                SendPipeStatus(pipeName, "CONFIG_ERROR");
                            }
                            return;
                        }
                    }

                    // Дешифровка только если ключ валиден
                    string authContent;
                    try
                    {
                        authContent = DecryptAuthFile(encryptedAuthFilePath, aesKey);
                    }
                    catch (Exception ex)
                    {
                        Logging.WriteToLogFile($"Ошибка расшифровки auth.enc: {ex.Message}");
                        if (pipeMode)
                        {
                            SendPipeStatus(pipeName, "CONFIG_ERROR");
                        }
                        return;
                    }
                    ParseAuthContent(authContent, out serverURL, out portMQTT, out loginMQTT, out passwordMQTT, out portQUIC);
                }
                else
                {
                    // Если нет ни одного файла, создаёт пустой конфиг "auth.txt"
                    Directory.CreateDirectory(configFolder);
                    File.WriteAllText(authFilePath,
                        "# IP-адрес или домен сервера FiReMQ (TCP)\n" +
                        "ServerURL=\n\n" +
                        "# TCP порт MQTT брокера (mTLS)\n" +
                        "PortMQTT=8783\n\n" +
                        "# Логин для подключения к MQTT брокеру\n" +
                        "LoginMQTT=\n\n" +
                        "# Пароль для подключения к MQTT брокеру\n" +
                        "PasswordMQTT=\n\n" +
                        "# UDP порт для подключения к QUIC-серверу (mTLS)\n" +
                        "PortQUIC=4242"
                    );

                    Console.WriteLine("Создан пустой файл 'auth.txt' в папке 'config'. Заполните его данными!");
                    Logging.WriteToLogFile("Создан пустой файл 'auth.txt' в папке 'config'. Заполните его данными!");
                    return;
                }

                // Обрабатывает режим работы через именованный канал (Named Pipe)
                if (pipeMode && encryptedFilesExist)
                {
                    // Шифрует auth.txt, если он был создан/обновлен
                    if (!string.IsNullOrEmpty(loginMQTT) && !string.IsNullOrEmpty(passwordMQTT) && File.Exists(authFilePath))
                    {
                        // Генерирует ключ и шифрует "auth.txt"
                        aesKey ??= GenerateAesKey();
                        EncryptAuthFile(authFilePath, encryptedAuthFilePath, aesKey, authAesKeyEnc, cert);
                    }

                    // Передаёт режим (mode) в HandlePipeMode
                    HandlePipeMode(pipeName, aesKeyEnc, clientCertEnc, clientKeyEnc, caCertEnc, serverURL ?? "", portMQTT ?? "8783", loginMQTT ?? "", passwordMQTT ?? "", portQUIC ?? "4242", cert, mode);
                }
                else if (pipeMode && !encryptedFilesExist)
                {
                    // Отправляет статус ошибки через pipe, если файлы сертификатов отсутствуют
                    Logging.WriteToLogFile("Необходимые зашифрованные файлы сертификатов отсутствуют.");
                    SendPipeStatus(pipeName, "CERTS_MISSING");
                }
                else if (encryptedFilesExist)
                {
                    // Вызывает обычный режим, если не запрошен Pipe Mode, но файлы уже зашифрованы
                    HandleNormalMode(clientCertPem, clientKeyPem, caCertPem, aesKeyEnc, clientCertEnc, clientKeyEnc, caCertEnc, cert);
                }
                else
                {
                    Logging.WriteToLogFile("Необходимые PEM файлы отсутствуют.");
                }
            }
            catch (Exception ex)
            {
                Logging.WriteToLogFile($"Произошла ошибка: {ex.Message}\n{ex.StackTrace}");
            }
        }

        // SendPipeStatus отправляет статус через именованный канал (для уведомления FiReAgent об ошибках)
        private static void SendPipeStatus(string pipeName, string status)
        {
            try
            {
                var pipeSecurity = new PipeSecurity();
                var identity = WindowsIdentity.GetCurrent();
                pipeSecurity.AddAccessRule(new PipeAccessRule(
                    identity.User,
                    PipeAccessRights.ReadWrite,
                    AccessControlType.Allow
                ));

                using var pipeServer = new NamedPipeServerStream(
                    pipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.None,
                    0,
                    0,
                    pipeSecurity);
                var connectTask = System.Threading.Tasks.Task.Run(() => pipeServer.WaitForConnection());
                if (!connectTask.Wait(TimeSpan.FromSeconds(10)))
                {
                    return;
                }

                using (var writer = new BinaryWriter(pipeServer, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    WriteData(writer, status);
                    writer.Flush();
                }

                var waitStart = DateTime.UtcNow;
                while (pipeServer.IsConnected && (DateTime.UtcNow - waitStart).TotalSeconds < 5)
                {
                    System.Threading.Thread.Sleep(50);
                }
            }
            catch (Exception ex)
            {
                Logging.WriteToLogFile($"Ошибка отправки статуса: {ex.Message}");
            }
        }

        // HandlePipeMode реализует режим работы через именованный канал для передачи расшифрованного конфига
        private static void HandlePipeMode(string pipeName, string aesKeyEnc, string clientCertEnc, string clientKeyEnc, string caCertEnc, string serverURL, string portMQTT, string loginMQTT, string passwordMQTT, string portQUIC, X509Certificate2 cert, string mode)
        {
            try
            {
                // Проверка наличия всех необходимых зашифрованных файлов
                if (!File.Exists(aesKeyEnc) || !File.Exists(clientCertEnc) || !File.Exists(clientKeyEnc) || !File.Exists(caCertEnc))
                {
                    Console.WriteLine("Необходимые зашифрованные файлы отсутствуют.");
                    Logging.WriteToLogFile("Необходимые зашифрованные файлы отсутствуют.");
                    SendPipeStatus(pipeName, "CERTS_MISSING");
                    return;
                }

                // Загружает ID для MQTT из файла или создаёт новый
                string mqtt_id = (mode == "full") ? GetOrCreateClientId() : ""; // Генерация MQTT ID ТОЛЬКО в режиме "full"

                // Получает закрытый ключ из сертификата
                RSA privateRsa = cert.GetRSAPrivateKey();
                if (privateRsa == null)
                {
                    Console.WriteLine("Закрытый ключ недоступен.");
                    Logging.WriteToLogFile("Закрытый ключ недоступен.");
                    return;
                }

                // Расшифровывает AES-ключа
                byte[] encryptedAesKey = File.ReadAllBytes(aesKeyEnc);
                byte[] aesKey;
                try
                {
                    aesKey = privateRsa.Decrypt(encryptedAesKey, RSAEncryptionPadding.OaepSHA256);
                }
                catch (Exception ex)
                {
                    Logging.WriteToLogFile($"Ошибка расшифровки AES-ключа (aeskey.enc): {ex.Message}");
                    SendPipeStatus(pipeName, "DECRYPT_ERROR");
                    return;
                }

                // Расшифровывает сертификаты
                string clientCert, clientKey, caCert;
                try
                {
                    clientCert = DecryptFile(clientCertEnc, aesKey);
                    clientKey = DecryptFile(clientKeyEnc, aesKey);
                    caCert = DecryptFile(caCertEnc, aesKey);
                }
                catch (Exception ex)
                {
                    Logging.WriteToLogFile($"Ошибка расшифровки сертификатов: {ex.Message}");
                    SendPipeStatus(pipeName, "DECRYPT_ERROR");
                    return;
                }

                // Настройка безопасности канала
                var pipeSecurity = new PipeSecurity();
                var identity = WindowsIdentity.GetCurrent();

                // Разрешает доступ текущему пользователю
                pipeSecurity.AddAccessRule(new PipeAccessRule(
                    identity.User,
                    PipeAccessRights.ReadWrite,
                    AccessControlType.Allow
                ));

                // Создание именованного канала с настройками безопасности
                using (var pipeServer = new NamedPipeServerStream(
                    pipeName,                   // Использует динамическое имя
                    PipeDirection.InOut,        // Двунаправленный режим
                    1,                          // Максимальное количество клиентов
                    PipeTransmissionMode.Byte,  // Режим передачи (байтовый)
                    PipeOptions.None,           // Дополнительные опции
                    0,                          // Размер буфера (0 - по умолчанию)
                    0,                          // Размер выходного буфера
                    pipeSecurity))              // Настройки безопасности
                {
                    try
                    {
                        // Асинхронное ожидание с таймаутом для предотвращения зависания
                        var connectTask = System.Threading.Tasks.Task.Run(() => pipeServer.WaitForConnection());
                        bool connected = connectTask.Wait(TimeSpan.FromSeconds(10));

                        if (!connected)
                        {
                           // Logging.WriteToLogFile("Таймаут ожидания подключения клиента (10 сек). Завершение.");
                            return;
                        }

                        Console.WriteLine("Канал подключен.");

                        // Передача данных через канал (leaveOpen: true предотвращает закрытие pipeServer)
                        using (var writer = new BinaryWriter(pipeServer, System.Text.Encoding.UTF8, leaveOpen: true))
                        {
                            // Отправляет статус "OK" первым сообщением для подтверждения готовности
                            WriteData(writer, "OK");
                            
                            // В режиме "full" передаёт все 8 значений (без QUIC-порта)
                            if (mode == "full")
                            {
                                WriteData(writer, serverURL);           // URL
                                WriteData(writer, portMQTT);            // TCP порт MQTT
                                WriteData(writer, loginMQTT);           // Логин
                                WriteData(writer, passwordMQTT);        // Пароль
                                WriteData(writer, mqtt_id);             // ID для MQTT
                                WriteData(writer, caCert);              // CA сертификат
                                WriteData(writer, clientCert);          // Клиентский сертификат
                                WriteData(writer, clientKey);           // Клиентский ключ
                                WriteData(writer, GetOutboundIP());     // Локальный IP-адрес
                                WriteData(writer, GetWindowsVersion()); // Версия Windows
                            }
                            else // В режиме "half" возвращает только URL, порт QUIC и сертификаты
                            {
                                WriteData(writer, serverURL);           // URL
                                WriteData(writer, portQUIC);            // UDP порт QUIC (только в half)
                                WriteData(writer, caCert);              // CA сертификат
                                WriteData(writer, clientCert);          // Клиентский сертификат
                                WriteData(writer, clientKey);           // Клиентский ключ
                                WriteData(writer, GetOutboundIP());     // Локальный IP-адрес
                                WriteData(writer, GetWindowsVersion()); // Версия Windows
                            }
                            writer.Flush(); // Немедленно отправляет данные
                        }

                        // Ожидает, пока клиент не закроет соединение (с таймаутом 5 секунд, требуется для Windows 8.1)
                        var waitStart = DateTime.UtcNow;
                        while (pipeServer.IsConnected && (DateTime.UtcNow - waitStart).TotalSeconds < 5)
                        {
                            System.Threading.Thread.Sleep(50); // Небольшая задержка для проверки состояния
                        }

                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        Logging.WriteToLogFile($"Ошибка доступа: {ex.Message}");
                    }
                    catch (IOException ex)
                    {
                        Logging.WriteToLogFile($"Ошибка ввода-вывода: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Logging.WriteToLogFile($"Ошибка в HandlePipeMode: {ex.Message}");
            }
        }

        // HandleNormalMode выполняет шифрование PEM-файлов при первом запуске
        private static void HandleNormalMode(string clientCertPem, string clientKeyPem, string caCertPem, string aesKeyEnc, string clientCertEnc, string clientKeyEnc, string caCertEnc, X509Certificate2 cert)
        {
            // Проверяет наличие всех необходимых PEM - файлов
            if (File.Exists(clientCertPem) && File.Exists(clientKeyPem) && File.Exists(caCertPem))
            {
                // Получает открытый ключ из сертификата
                RSA rsa = cert.GetRSAPublicKey();
                if (rsa == null)
                {
                    Logging.WriteToLogFile("Не удалось получить открытый ключ.");
                    return;
                }

                // Инициализирует AES для генерации симметричного ключа
                using Aes aes = Aes.Create();
                aes.KeySize = 256;
                aes.GenerateKey();
                byte[] aesKey = aes.Key;

                // Шифрование AES-ключа открытым ключом сертификата
                byte[] encryptedAesKey = rsa.Encrypt(aesKey, RSAEncryptionPadding.OaepSHA256);
                File.WriteAllBytes(aesKeyEnc, encryptedAesKey);

                // Шифрование файлов сертификатов
                EncryptFile(clientCertPem, clientCertEnc, aesKey);
                EncryptFile(clientKeyPem, clientKeyEnc, aesKey);
                EncryptFile(caCertPem, caCertEnc, aesKey);

                // Удаление исходных PEM-файлов после шифрования
                File.Delete(clientCertPem);
                File.Delete(clientKeyPem);
                File.Delete(caCertPem);

                Console.WriteLine("Сертификаты зашифрованы.");
                Logging.WriteToLogFile("Сертификаты зашифрованы.");
            }
            else
            {
                Console.WriteLine("Необходимые PEM файлы в папке 'cert' отсутствуют.");
                Logging.WriteToLogFile("Необходимые файлы в папке 'config' отсутствуют.");
            }
        }

        // HandleSysInfoMode отправляет только локальный IP-адрес и версию Windows через именованный канал, без расшифровки сертификатов и учётных данных
        private static void HandleSysInfoMode(string pipeName)
        {
            try
            {
                var pipeSecurity = new PipeSecurity();
                var identity = WindowsIdentity.GetCurrent();
                pipeSecurity.AddAccessRule(new PipeAccessRule(
                identity.User,
                PipeAccessRights.ReadWrite,
                AccessControlType.Allow
                ));

                using var pipeServer = new NamedPipeServerStream(
                pipeName,
                PipeDirection.InOut,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.None,
                0, 0,
                pipeSecurity);

                var connectTask = System.Threading.Tasks.Task.Run(() => pipeServer.WaitForConnection());
                if (!connectTask.Wait(TimeSpan.FromSeconds(10)))
                {
                    return;
                }

                using (var writer = new BinaryWriter(pipeServer, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    WriteData(writer, "OK");
                    WriteData(writer, GetOutboundIP());     // Локальный (серый) IP-адрес, с повторными попытками при неудаче
                    WriteData(writer, GetWindowsVersion()); // Версия Windows
                    writer.Flush();
                }

                WaitPipeClose(pipeServer);
            }
            catch (Exception ex)
            {
                Logging.WriteToLogFile($"Ошибка в HandleSysInfoMode: {ex.Message}");
            }
        }

        // HandleUpdateAuthMode обрабатывает запрос обновления MQTT-авторизации через именованный канал
        private static void HandleUpdateAuthMode(string pipeName, string encryptedAuthFilePath, string authAesKeyEnc, string aesKeyEnc, X509Certificate2 cert)
        {
            try
            {
                // Настройка безопасности канала
                var pipeSecurity = new PipeSecurity();
                var identity = WindowsIdentity.GetCurrent();
                pipeSecurity.AddAccessRule(new PipeAccessRule(
                    identity.User,
                    PipeAccessRights.ReadWrite,
                    AccessControlType.Allow
                ));

                // Создание двунаправленного именованного канала
                using var pipeServer = new NamedPipeServerStream(
                    pipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.None,
                    0, 0,
                    pipeSecurity);
                // Ожидание подключения FiReAgent с таймаутом
                var connectTask = System.Threading.Tasks.Task.Run(() => pipeServer.WaitForConnection());
                if (!connectTask.Wait(TimeSpan.FromSeconds(10)))
                {
                    Logging.WriteToLogFile("Таймаут ожидания подключения для update_auth.");
                    return;
                }

                string responseJson;

                try
                {
                    // Читает JSON с новыми учётными данными от FiReAgent
                    string credentialsJson;
                    using (var reader = new BinaryReader(pipeServer, System.Text.Encoding.UTF8, leaveOpen: true))
                    {
                        credentialsJson = ReadData(reader);
                    }

                    // Парсит новые учётные данные
                    if (!TryParseCredentialsJson(credentialsJson, out string newLogin, out string newPassword))
                    {
                        string errMsg = "Некорректный формат учётных данных";
                        Logging.WriteToLogFile($"Ошибка обновления MQTT-авторизации: {errMsg}");
                        responseJson = BuildUpdateAuthResponse("error", errMsg);
                    }
                    // Проверяет наличие зашифрованного конфига
                    else if (!File.Exists(encryptedAuthFilePath) || !File.Exists(authAesKeyEnc))
                    {
                        string errMsg = "Зашифрованный конфиг auth.enc или auth_aeskey.enc не найден";
                        Logging.WriteToLogFile($"Ошибка обновления MQTT-авторизации: {errMsg}");
                        responseJson = BuildUpdateAuthResponse("error", errMsg);
                    }
                    // Проверяет наличие зашифрованного AES-ключа сертификатов (обязателен для работы после перезапуска)
                    else if (!File.Exists(aesKeyEnc))
                    {
                        string errMsg = "Файл aeskey.enc отсутствует. Обновление auth.enc отменено";
                        Logging.WriteToLogFile($"Ошибка обновления MQTT-авторизации: {errMsg}");
                        responseJson = BuildUpdateAuthResponse("error", errMsg);
                    }
                    else
                    {
                        // Расшифровывает текущий конфиг для получения существующих значений
                        byte[] aesKey;
                        string authContent;
                        try
                        {
                            aesKey = DecryptAesKey(authAesKeyEnc, cert);
                            authContent = DecryptAuthFile(encryptedAuthFilePath, aesKey);
                        }
                        catch (Exception ex)
                        {
                            string errMsg = $"Ошибка расшифровки текущего конфига: {ex.Message}";
                            Logging.WriteToLogFile($"Ошибка обновления MQTT-авторизации: {errMsg}");
                            responseJson = BuildUpdateAuthResponse("error", errMsg);

                            // Отправляет ответ и завершает
                            using (var writer = new BinaryWriter(pipeServer, System.Text.Encoding.UTF8, leaveOpen: true))
                            {
                                WriteData(writer, responseJson);
                                writer.Flush();
                            }
                            WaitPipeClose(pipeServer);
                            return;
                        }

                        // Извлекает текущие параметры (ServerURL, PortMQTT, PortQUIC остаются прежними)
                        ParseAuthContent(authContent, out string serverURL, out string portMQTT, out _, out _, out string portQUIC);

                        // Формирует обновлённое содержимое конфига с новыми учётными данными
                        string newContent = $"ServerURL={serverURL}\nPortMQTT={portMQTT}\nLoginMQTT={newLogin}\nPasswordMQTT={newPassword}\nPortQUIC={portQUIC}";

                        // Генерирует новый AES-ключ и перешифровывает конфиг
                        byte[] newAesKey = GenerateAesKey();
                        EncryptAuthContent(newContent, encryptedAuthFilePath, newAesKey, authAesKeyEnc, cert);

                        responseJson = BuildUpdateAuthResponse("success", null);
                        Logging.WriteToLogFile("MQTT-авторизация успешно обновлена в auth.enc.");
                    }
                }
                catch (Exception ex)
                {
                    string errMsg = $"Не удалось обновить auth.enc: {ex.Message}";
                    Logging.WriteToLogFile($"Ошибка обновления MQTT-авторизации: {errMsg}");
                    responseJson = BuildUpdateAuthResponse("error", errMsg);
                }

                // Отправляет JSON-ответ обратно в FiReAgent
                using (var writer = new BinaryWriter(pipeServer, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    WriteData(writer, responseJson);
                    writer.Flush();
                }

                // Ожидает, пока клиент не прочитает ответ и закроет соединение
                WaitPipeClose(pipeServer);
            }
            catch (Exception ex)
            {
                Logging.WriteToLogFile($"Ошибка в HandleUpdateAuthMode: {ex.Message}");
            }
        }

        // WaitPipeClose ожидает закрытия соединения клиентом с таймаутом (требуется для Windows 8.1)
        private static void WaitPipeClose(NamedPipeServerStream pipeServer)
        {
            var waitStart = DateTime.UtcNow;
            while (pipeServer.IsConnected && (DateTime.UtcNow - waitStart).TotalSeconds < 5)
            {
                System.Threading.Thread.Sleep(50);
            }
        }

        // BuildUpdateAuthResponse формирует JSON-ответ для операции обновления MQTT-авторизации
        private static string BuildUpdateAuthResponse(string answer, string description)
        {
            string escapedAnswer = EscapeJsonString(answer);
            if (string.IsNullOrEmpty(description))
                return $"{{\"Answer\":\"{escapedAnswer}\"}}";

            string escapedDesc = EscapeJsonString(description);
            return $"{{\"Answer\":\"{escapedAnswer}\",\"Description\":\"{escapedDesc}\"}}";
        }

        // EscapeJsonString экранирует спецсимволы в строке для безопасного включения в JSON
        private static string EscapeJsonString(string str)
        {
            if (string.IsNullOrEmpty(str)) return str;
            return str
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\n", "\\n")
                .Replace("\r", "\\r")
                .Replace("\t", "\\t");
        }

        // TryParseCredentialsJson извлекает логин и пароль из JSON-объекта с учётными данными
        private static bool TryParseCredentialsJson(string json, out string username, out string password)
        {
            username = ExtractJsonStringValue(json, "Username_MQTT");
            password = ExtractJsonStringValue(json, "Password_MQTT");
            return !string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password);
        }

        // ExtractJsonStringValue извлекает строковое значение по ключу из простого JSON-объекта
        private static string ExtractJsonStringValue(string json, string key)
        {
            // Ищет паттерн "key" : "value"
            string searchKey = "\"" + key + "\"";
            int keyIdx = json.IndexOf(searchKey, StringComparison.Ordinal);
            if (keyIdx < 0) return null;

            int colonIdx = json.IndexOf(':', keyIdx + searchKey.Length);
            if (colonIdx < 0) return null;

            int openQuote = json.IndexOf('"', colonIdx + 1);
            if (openQuote < 0) return null;

            // Находит закрывающую кавычку с учётом экранирования
            int closeQuote = openQuote + 1;
            while (closeQuote < json.Length)
            {
                if (json[closeQuote] == '"' && json[closeQuote - 1] != '\\')
                    break;
                closeQuote++;
            }
            if (closeQuote >= json.Length) return null;

            return json.Substring(openQuote + 1, closeQuote - openQuote - 1);
        }

        // ParseAuthContent разбирает содержимое конфиг файла "auth.txt"
        private static void ParseAuthContent(string content, out string serverURL, out string portMQTT, out string loginMQTT, out string passwordMQTT, out string portQUIC)
        {
            serverURL = "";
            portMQTT = "8783";
            loginMQTT = null;
            passwordMQTT = null;
            portQUIC = "4242";
            
            string[] lines = content.Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#"))
                    continue; // Пропускает пустые строки и комментарии

                int sep = line.IndexOf('=');
                string key, value;

                if (sep >= 0)
                {
                    key = line.Substring(0, sep).Trim().ToLowerInvariant();
                    value = line.Substring(sep + 1).Trim();
                }
                else
                {
                    key = line.Trim().ToLowerInvariant();
                    value = "";
                }

                switch (key)
                {
                    case "serverurl": serverURL = value; break;
                    case "portmqtt": portMQTT = string.IsNullOrEmpty(value) ? "8783" : value; break;
                    case "loginmqtt": loginMQTT = value; break;
                    case "passwordmqtt": passwordMQTT = value; break;
                    case "portquic": portQUIC = string.IsNullOrEmpty(value) ? "4242" : value; break;
                }
            }
        }
    }
}