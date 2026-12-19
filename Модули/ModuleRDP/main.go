// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

package main

import (
	"context"
	"crypto/tls"
	"encoding/binary"
	"encoding/json"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"time"
	"unicode"

	"github.com/Microsoft/go-winio"
	"golang.org/x/sys/windows/registry"
)

const CurrentVersion = "15.12.26" // Текущая версия ModuleRDP в формате "дд.мм.гг"

// allowedModuleDir единственная папка, из которой разрешён запуск модуля
const allowedModuleDir = `C:\Program Files\FiReAgent`

// isRunFromAllowedDir проверяет, что EXE лежит в разрешённой папке (без подпапок)
func isRunFromAllowedDir() bool {
	exePath, err := os.Executable()
	if err != nil {
		return false
	}
	// Раскрывает символические ссылки и junction, чтобы нельзя было обойти проверку подменой пути
	realPath, err := filepath.EvalSymlinks(exePath)
	if err != nil {
		return false
	}
	realDir := filepath.Clean(filepath.Dir(realPath))
	return strings.EqualFold(realDir, filepath.Clean(allowedModuleDir))
}

// ModuleData описывает данные, получаемые от FiReAgent
type ModuleData struct {
	Token        string `json:"Token"`
	MqttID       string `json:"mqttID"`
	URL          string `json:"URL"`
	PortQUIC     string `json:"PortQUIC"`
	ServerCaCert []byte `json:"serverCaCert"`
	ClientCert   []byte `json:"clientCert"`
	ClientKey    []byte `json:"clientKey"`
}

// Response описывает JSON-ответ для FiReAgent
type Response struct {
	RDP_Execution string `json:"RDP_Execution"` // "Успех" или "Ошибка"
	Description   string `json:"Description,omitempty"`
	Answer        string `json:"Answer"` // Дата и время окончания работы модуля
}

func main() {
	// Запуск разрешён только из "C:\Program Files\FiReAgent\"
	if !isRunFromAllowedDir() {
		return
	}

	if len(os.Args) >= 2 && strings.EqualFold(os.Args[1], "--version") {
		fmt.Printf("Версия \"ModuleRDP\": %s\n", CurrentVersion)
		return
	}

	if len(os.Args) < 4 {
		fmt.Println("Недостаточно аргументов...")
		WriteToLogFile("Попытка запуска модуля с недостаточным количеством аргументов...")
		return
	}

	baseTimeHex := os.Args[1]
	if os.Args[2] != "--pipe" || !strings.HasPrefix(os.Args[3], "--pipename=") {
		fmt.Println("Неверный формат аргументов")
		WriteToLogFile("Попытка запуска модуля с неверным форматом аргументов...")
		return
	}
	pipeName := `\\.\pipe\` + strings.TrimPrefix(os.Args[3], "--pipename=")

	regBaseTimeHex, err := getBaseTimeHex()
	if err != nil {
		WriteToLogFile("Ошибка чтения реестра для получения BaseTime: %v", err)
		return
	}
	if baseTimeHex != regBaseTimeHex {
		WriteToLogFile("Неверные данные в аргументе BaseTime!")
		return
	}

	ln, err := winio.ListenPipe(pipeName, nil)
	if err != nil {
		WriteToLogFile("Ошибка создания канала: %v", err)
		return
	}
	defer ln.Close()

	conn, err := ln.Accept()
	if err != nil {
		WriteToLogFile("Ошибка принятия подключения к каналу: %v", err)
		return
	}
	defer conn.Close()

	data, err := readPipeData(conn)
	if err != nil {
		WriteToLogFile("Ошибка чтения данных из канала: %v", err)
		return
	}

	var md ModuleData
	if err := json.Unmarshal(data, &md); err != nil {
		WriteToLogFile("Ошибка разбора JSON: %v", err)
		return
	}
	clearSensitive(data)

	defer func() {
		md.Token = ""
		clearSensitive(md.ServerCaCert, md.ClientCert, md.ClientKey)
		runtime.GC()
	}()

	// Если FiReAgent закрыл канал (остановка службы, падение) — туннель останавливается
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	go func() {
		_, _ = io.Copy(io.Discard, conn)
		cancel()
	}()

	finalResp := RunTunnel(ctx, &md)
	if err := writePipeData(conn, []byte(finalResp)); err != nil {
		WriteToLogFile("Ошибка отправки результата: %v", err)
	}
}

// readPipeData читает бинарные данные из канала с префиксом длины
func readPipeData(conn io.Reader) ([]byte, error) {
	var length int32
	if err := binary.Read(conn, binary.LittleEndian, &length); err != nil {
		return nil, fmt.Errorf("ошибка чтения длины данных: %w", err)
	}
	data := make([]byte, length)
	if _, err := io.ReadFull(conn, data); err != nil {
		return nil, fmt.Errorf("ошибка чтения данных: %w", err)
	}
	return data, nil
}

// writePipeData отправляет бинарные данные через канал с префиксом длины
func writePipeData(conn io.Writer, data []byte) error {
	if err := binary.Write(conn, binary.LittleEndian, int32(len(data))); err != nil {
		return fmt.Errorf("ошибка записи длины данных: %w", err)
	}
	if _, err := conn.Write(data); err != nil {
		return fmt.Errorf("ошибка записи данных: %w", err)
	}
	return nil
}

// getBaseTimeHex получает значение BaseTime из реестра и переводит его в HEX
func getBaseTimeHex() (string, error) {
	key, err := registry.OpenKey(registry.LOCAL_MACHINE, `SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters`, registry.QUERY_VALUE)
	if err != nil {
		return "", fmt.Errorf("не удалось открыть реестр: %w", err)
	}
	defer key.Close()

	baseTime, _, err := key.GetIntegerValue("BaseTime")
	if err != nil {
		return "", fmt.Errorf("не удалось получить данные из реестра: %w", err)
	}
	return fmt.Sprintf("%08x", baseTime), nil
}

// createResponse создаёт JSON-ответ для передачи по именованному каналу
func createResponse(execution, description string) string {
	if description != "" {
		runes := []rune(description)
		runes[0] = unicode.ToUpper(runes[0])
		description = string(runes)
	}
	jsonResp, err := json.Marshal(Response{
		RDP_Execution: execution,
		Description:   description,
		Answer:        time.Now().Format("02.01.06(15:04:05)"),
	})
	if err != nil {
		return fmt.Sprintf("error: ошибка маршалинга JSON: %v", err)
	}
	return string(jsonResp)
}

// clearSensitive обнуляет чувствительные данные в ОЗУ
func clearSensitive(args ...any) {
	for _, arg := range args {
		switch v := arg.(type) {
		case []byte:
			for i := range v {
				v[i] = 0
			}
		case *tls.Certificate:
			for i := range v.Certificate {
				for j := range v.Certificate[i] {
					v.Certificate[i][j] = 0
				}
				v.Certificate[i] = nil
			}
			v.PrivateKey = nil
		}
	}
	runtime.GC()
}
