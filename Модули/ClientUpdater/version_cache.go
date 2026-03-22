// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

package main

import (
	"context"
	"encoding/json"
	"fmt"
	"log"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"strings"
	"syscall"
	"time"
)

const (
	cacheSubDir    = `config\Cache`                // Подпапка для кэша версий
	cacheFileName  = "update_FiReAgent_cache.json" // Имя файла кэша версий
	versionTimeout = 10 * time.Second              // Таймаут на получение версии от EXE
)

// VersionCacheData структура кэша версий для отправки на сервер FiReMQ
type VersionCacheData struct {
	LastCheck string            `json:"last_check"` // Дата/время последней проверки обновлений (формат "дд.мм.гг(ЧЧ:ММ:СС)")
	FiReAgent string            `json:"FiReAgent"`  // Версия основного исполняемого файла FiReAgent (формат "дд.мм.гг")
	Modules   map[string]string `json:"modules"`    // Динамический список модулей и их версий
}

// versionRe регулярное выражение для извлечения версии в формате "дд.мм.гг"
var versionRe = regexp.MustCompile(`\d{2}\.\d{2}\.\d{2}`)

// generateVersionCache собирает версии всех EXE модулей в базовой директории и сохраняет в JSON кэш
func generateVersionCache() {
	// Создаёт директорию кэша, если она не существует
	cacheDir := filepath.Join(baseDir, cacheSubDir)
	if err := os.MkdirAll(cacheDir, 0755); err != nil {
		log.Printf("Предупреждение: не удалось создать директорию кэша %s: %v", cacheDir, err)
		return
	}

	// Читает список файлов в базовой директории
	entries, err := os.ReadDir(baseDir)
	if err != nil {
		log.Printf("Предупреждение: не удалось прочитать директорию %s: %v", baseDir, err)
		return
	}

	data := VersionCacheData{
		LastCheck: time.Now().Local().Format(customTimeLayout), // Формирование даты и времени
		Modules:   make(map[string]string),
	}

	// Определяет имя текущего исполняемого файла (ClientUpdater) для получения версии из константы
	myExe, _ := os.Executable()
	myExeName := strings.ToLower(filepath.Base(myExe))

	for _, entry := range entries {
		if entry.IsDir() {
			continue
		}

		name := entry.Name()
		nameLower := strings.ToLower(name)

		// Пропускает не-EXE файлы
		if !strings.HasSuffix(nameLower, ".exe") {
			continue
		}

		// Пропускает временные файлы самообновления (_new.exe)
		if strings.HasSuffix(nameLower, "_new.exe") {
			continue
		}

		// Имя модуля без расширения .exe
		modName := strings.TrimSuffix(name, filepath.Ext(name))

		// ClientUpdater — версия берётся из константы (не запускает самого себя)
		if strings.EqualFold(nameLower, myExeName) {
			data.Modules[modName] = CurrentVersion
			continue
		}

		// Получает версию EXE файла, запуская его с ключом --version
		exePath := filepath.Join(baseDir, name)
		ver := getExeVersion(exePath)

		// FiReAgent — записывается в отдельное поле (не является модулем)
		if strings.EqualFold(modName, "FiReAgent") {
			data.FiReAgent = ver
		} else {
			data.Modules[modName] = ver
		}
	}

	// Предупреждение, если FiReAgent не найден
	if data.FiReAgent == "" {
		log.Printf("Предупреждение: FiReAgent.exe не найден в %s", baseDir)
	}

	// Сохраняет кэш версий в файл
	cachePath := filepath.Join(cacheDir, cacheFileName)
	if err := saveVersionCache(cachePath, data); err != nil {
		log.Printf("Предупреждение: не удалось сохранить кэш версий: %v", err)
		return
	}

	log.Printf("Кэш версий сохранён: %s", cachePath)
}

// getExeVersion запускает EXE с ключом --version и извлекает версию из вывода
func getExeVersion(exePath string) string {
	ctx, cancel := context.WithTimeout(context.Background(), versionTimeout)
	defer cancel()

	cmd := exec.CommandContext(ctx, exePath, "--version")
	cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true}
	out, err := cmd.CombinedOutput()

	// Проверяет таймаут
	if ctx.Err() == context.DeadlineExceeded {
		return "таймаут"
	}

	if err != nil {
		return "неизвестно"
	}

	// Извлекает версию в формате "дд.мм.гг" из вывода
	match := versionRe.FindString(strings.TrimSpace(string(out)))
	if match == "" {
		return "неизвестно"
	}

	return match
}

// saveVersionCache сохраняет данные кэша версий в JSON файл (атомарная запись)
func saveVersionCache(path string, data VersionCacheData) error {
	jsonData, err := json.MarshalIndent(data, "", "  ")
	if err != nil {
		return fmt.Errorf("ошибка маршалинга JSON: %w", err)
	}

	// Атомарная запись через временный файл
	tmp := path + ".tmp"
	if err := os.WriteFile(tmp, jsonData, 0644); err != nil {
		return fmt.Errorf("ошибка записи временного файла: %w", err)
	}
	_ = os.Remove(path)
	if err := os.Rename(tmp, path); err != nil {
		_ = os.Remove(tmp)
		return fmt.Errorf("ошибка переименования: %w", err)
	}

	return nil
}
