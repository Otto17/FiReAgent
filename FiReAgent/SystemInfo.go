// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

package main

import (
	"context"
	"encoding/json"
	"fmt"
	"log"
	"time"

	"github.com/eclipse/paho.golang/autopaho"
	"github.com/eclipse/paho.golang/paho"
	"github.com/google/uuid"
)

// sendSystemInfo отправляет информацию о системе (IP-адрес и название ОС Windows) на сервер
func sendSystemInfo(cm *autopaho.ConnectionManager, localIP, windowsVer string) {
	type SystemInfoMessage struct {
		LocalIP string `json:"LocalIP"`
		Windows string `json:"Windows"`
	}

	sysMsg := SystemInfoMessage{
		LocalIP: localIP,
		Windows: windowsVer,
	}

	// Сериализует структуру сообщения
	msg, err := json.Marshal(sysMsg)
	if err != nil {
		log.Printf("Ошибка сериализации данных системы: %v", err)
		return
	}

	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()

	// Отправляет сообщение в топик (с таймаутом)
	if _, err := cm.Publish(ctx, &paho.Publish{
		QoS:     2,
		Topic:   "Data/DB",
		Payload: msg,
	}); err != nil {
		log.Printf("Ошибка отправки данных системы: %v", err)
	}
}

// getSystemInfoFromModule запрашивает у ModuleCrypto актуальные данные о системе (локальный IP-адрес и версию Windows) через лёгкий режим "sysinfo"
// Используется для повторной проверки IP-адреса после восстановления MQTT-соединения
func getSystemInfoFromModule() (localIP, windowsVer string, err error) {
	pipeGUID := uuid.New().String()

	baseTimeHex, err := GetBaseTimeHex()
	if err != nil {
		return "", "", fmt.Errorf("ошибка получения BaseTimeHex: %v", err)
	}

	conn, err := StartModuleAndConnect("ModuleCrypto.exe", pipeGUID, baseTimeHex, "sysinfo")
	if err != nil {
		return "", "", err
	}
	defer conn.Close()

	status, err := ReadPipeData(conn)
	if err != nil {
		return "", "", fmt.Errorf("ошибка чтения статуса от ModuleCrypto: %v", err)
	}
	if string(status) != "OK" {
		return "", "", fmt.Errorf("ошибка от ModuleCrypto: %s", status)
	}

	ipBytes, err := ReadPipeData(conn)
	if err != nil {
		return "", "", fmt.Errorf("ошибка чтения локального IP: %v", err)
	}

	winBytes, err := ReadPipeData(conn)
	if err != nil {
		return "", "", fmt.Errorf("ошибка чтения версии Windows: %v", err)
	}

	return string(ipBytes), string(winBytes), nil
}
