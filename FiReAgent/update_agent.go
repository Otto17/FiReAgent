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
	"sync"
	"syscall"
	"time"

	"github.com/eclipse/paho.golang/paho"
)

const (
	versionCacheSubDir = `config\Cache`                // Поддиректория кэша версий
	versionCacheFile   = "update_FiReAgent_cache.json" // Имя файла кэша версий
)

// Защита от повторного запуска проверки обновлений (общая для планировщика и принудительной проверки)
var (
	updateCheckMu      sync.Mutex
	updateCheckRunning bool
)

// versionCacheData структура кэша версий (соответствует формату, создаваемому ClientUpdater)
type versionCacheData struct {
	LastCheck string            `json:"last_check"` // Дата/время последней проверки обновлений (формат "дд.мм.гг(ЧЧ:ММ:СС)")
	FiReAgent string            `json:"FiReAgent"`  // Версия основного исполняемого файла FiReAgent
	Modules   map[string]string `json:"modules"`    // Динамический список модулей и их версий
}

// checkUpdateRequest описывает входящий MQTT-запрос принудительной проверки обновлений от сервера
type checkUpdateRequest struct {
	UpdateAgent string `json:"UpdateAgent"`
}

// getVersionCachePath возвращает полный путь к файлу кэша версий
func getVersionCachePath() string {
	exePath, err := os.Executable()
	if err != nil {
		return ""
	}
	return filepath.Join(filepath.Dir(exePath), versionCacheSubDir, versionCacheFile)
}

// readVersionCache читает и валидирует файл кэша версий
func readVersionCache() (*versionCacheData, error) {
	cachePath := getVersionCachePath()
	if cachePath == "" {
		return nil, fmt.Errorf("не удалось определить путь к кэшу версий")
	}

	data, err := os.ReadFile(cachePath)
	if err != nil {
		return nil, err
	}

	var cache versionCacheData
	if err := json.Unmarshal(data, &cache); err != nil {
		return nil, fmt.Errorf("кэш версий повреждён: %w", err)
	}

	// Валидация обязательных полей
	if cache.LastCheck == "" || cache.FiReAgent == "" {
		return nil, fmt.Errorf("кэш версий содержит пустые обязательные поля")
	}

	return &cache, nil
}

// sendVersionCache отправляет кэш версий на сервер через MQTT (QoS 2)
func sendVersionCache(mqttSvc *MQTTService) {
	cache, err := readVersionCache()
	if err != nil {
		// Логирует ошибку, если файл повреждён, но игнорирует, если файла просто нет
		if !os.IsNotExist(err) {
			log.Printf("Обновления: ошибка чтения кэша версий: %v", err)
		}
		return
	}

	data, err := json.Marshal(cache)
	if err != nil {
		log.Printf("Обновления: ошибка сериализации кэша версий: %v", err)
		return
	}

	topic := fmt.Sprintf("Client/%s/UpdateVersions", mqttSvc.mqttID)
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()

	if _, err := mqttSvc.client.Publish(ctx, &paho.Publish{
		Topic:   topic,
		Payload: data,
		QoS:     2,
	}); err != nil {
		log.Printf("Обновления: ошибка отправки кэша версий: %v", err)
	}
}

// processCheckUpdateMessage обрабатывает запрос принудительной проверки обновлений от сервера
func processCheckUpdateMessage(mqttSvc *MQTTService, payload []byte) error {
	var req checkUpdateRequest
	if err := json.Unmarshal(payload, &req); err != nil {
		log.Printf("Обновления: ошибка разбора JSON команды от сервера: %v", err)
		return nil
	}

	if req.UpdateAgent != "check_update" {
		return nil
	}

	// Защита от повторного запуска (общая с планировщиком)
	if !tryAcquireUpdateCheck() {
		log.Println("Обновления: запрос проверки обновлений проигнорирован (проверка уже выполняется)")
		return nil
	}
	defer releaseUpdateCheck()

	log.Println("Обновления: получен запрос принудительной проверки обновлений")

	// Ожидает завершения всех активных задач перед запуском ClientUpdater
	waitForActiveTasks(mqttSvc)

	// Запускает ClientUpdater и ожидает его завершения
	runClientUpdaterSync(mqttSvc)

	// Отправляет обновлённый кэш версий на сервер
	sendVersionCache(mqttSvc)

	return nil
}

// waitForActiveTasks ожидает завершения всех активных операций, кроме текущей (проверки обновлений)
func waitForActiveTasks(mqttSvc *MQTTService) {
	for {
		if mqttSvc.ops.IsStopping() {
			return
		}
		// Текущий обработчик сам является операцией, поэтому ожидает пока не останется только он
		if mqttSvc.ops.ActiveCount() <= 1 {
			return
		}
		time.Sleep(500 * time.Millisecond)
	}
}

// runClientUpdaterSync запускает ClientUpdater с CU_DETACHED=1 и ожидает его завершения
func runClientUpdaterSync(mqttSvc *MQTTService) {
	if mqttSvc.ops.IsStopping() {
		return
	}

	exePath, err := os.Executable()
	if err != nil {
		log.Printf("Обновления: не удалось определить путь к исполняемому файлу: %v", err)
		return
	}
	updaterPath := filepath.Join(filepath.Dir(exePath), "ClientUpdater.exe")

	if _, err := os.Stat(updaterPath); err != nil {
		log.Printf("Обновления: ClientUpdater.exe не найден: %v", err)
		return
	}

	cmd := exec.Command(updaterPath)
	// Устанавливает CU_DETACHED=1, чтобы ClientUpdater не перезапускал себя для отвязки от родителя
	cmd.Env = append(os.Environ(), "CU_DETACHED=1")
	cmd.SysProcAttr = &syscall.SysProcAttr{
		HideWindow:    true,
		CreationFlags: createBreakawayFromJob | createNewProcessGroup,
	}

	if err := cmd.Start(); err != nil {
		log.Printf("Обновления: не удалось запустить ClientUpdater: %v", err)
		return
	}

	// Ожидает завершения (если ClientUpdater найдёт обновления и остановит FiReAgent — процесс умрёт, Wait не вернётся)
	if err := cmd.Wait(); err != nil {
		log.Printf("Обновления: ClientUpdater завершился с ошибкой: %v", err)
	}
}

// tryAcquireUpdateCheck пытается захватить флаг проверки обновлений (защита от дублирования)
func tryAcquireUpdateCheck() bool {
	updateCheckMu.Lock()
	defer updateCheckMu.Unlock()
	if updateCheckRunning {
		return false
	}
	updateCheckRunning = true
	return true
}

// releaseUpdateCheck освобождает флаг проверки обновлений
func releaseUpdateCheck() {
	updateCheckMu.Lock()
	updateCheckRunning = false
	updateCheckMu.Unlock()
}
