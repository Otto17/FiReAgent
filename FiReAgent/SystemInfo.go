// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

package main

import (
	"context"
	"encoding/json"
	"log"
	"time"

	"github.com/eclipse/paho.golang/autopaho"
	"github.com/eclipse/paho.golang/paho"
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
