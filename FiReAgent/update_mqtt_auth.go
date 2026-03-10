// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

package main

import (
	"context"
	"encoding/json"
	"fmt"
	"log"
	"time"

	"github.com/eclipse/paho.golang/paho"
	"github.com/google/uuid"
)

// updateMQTTAuthRequest описывает структуру входящего запроса на обновление MQTT-авторизации
type updateMQTTAuthRequest struct {
	UsernameMQTT string `json:"Username_MQTT"`
	PasswordMQTT string `json:"Password_MQTT"`
}

// updateMQTTAuthAnswer описывает структуру ответа на запрос обновления MQTT-авторизации
type updateMQTTAuthAnswer struct {
	Answer      string `json:"Answer"`
	Description string `json:"Description,omitempty"`
}

// processUpdateMQTTAuth обрабатывает запрос на обновление MQTT-авторизации от сервера
func processUpdateMQTTAuth(mqttSvc *MQTTService, payload []byte) error {
	// Десериализует входящий JSON с новыми учётными данными
	var req updateMQTTAuthRequest
	if err := json.Unmarshal(payload, &req); err != nil {
		errDesc := fmt.Sprintf("Ошибка разбора JSON: %v", err)
		sendUpdateMQTTAuthAnswer(mqttSvc, "error", errDesc)
		return fmt.Errorf("%s", errDesc)
	}

	// Проверяет наличие обязательных полей
	if req.UsernameMQTT == "" || req.PasswordMQTT == "" {
		errDesc := "Получены пустые учётные данные"
		sendUpdateMQTTAuthAnswer(mqttSvc, "error", errDesc)
		return fmt.Errorf("%s", errDesc)
	}

	// Временно сохраняет конфиденциальные данные, прежде чем обнулить их в исходной структуре
	usernameBytes := []byte(req.UsernameMQTT)
	passwordBytes := []byte(req.PasswordMQTT)
	req.UsernameMQTT = ""
	req.PasswordMQTT = ""
	defer clearSensitive(usernameBytes, passwordBytes)

	// Запускает ModuleCrypto для обновления auth.enc новыми учётными данными
	cryptoAnswer, cryptoDesc, err := callModuleCryptoUpdateAuth(string(usernameBytes), string(passwordBytes))
	if err != nil {
		errDesc := fmt.Sprintf("Ошибка взаимодействия с ModuleCrypto: %v", err)
		sendUpdateMQTTAuthAnswer(mqttSvc, "error", errDesc)
		return fmt.Errorf("%s", errDesc)
	}

	// Если ModuleCrypto вернул ошибку — отправляет описание серверу без переподключения
	if cryptoAnswer != "success" {
		sendUpdateMQTTAuthAnswer(mqttSvc, "error", cryptoDesc)
		return fmt.Errorf("ModuleCrypto: %s", cryptoDesc)
	}

	// ModuleCrypto успешно обновил auth.enc — переподключается с новыми учётными данными
	if err := mqttSvc.Reconnect(); err != nil {
		// Переподключение не удалось — отправляет ошибку через текущее соединение (если ещё доступно)
		errDesc := fmt.Sprintf("Ошибка переподключения: %v", err)
		sendUpdateMQTTAuthAnswer(mqttSvc, "error", errDesc)
		return fmt.Errorf("%s", errDesc)
	}

	// Отправляет успешный ответ серверу через новое соединение
	sendUpdateMQTTAuthAnswer(mqttSvc, "success", "")

	log.Println("MQTT-авторизация успешно обновлена, выполнено переподключение")
	return nil
}

// callModuleCryptoUpdateAuth запускает ModuleCrypto для обновления учётных данных в auth.enc
func callModuleCryptoUpdateAuth(username, password string) (answer, description string, err error) {
	pipeGUID := uuid.New().String()

	// Получает BaseTimeHex для защиты от несанкционированного запуска модуля
	baseTimeHex, err := GetBaseTimeHex()
	if err != nil {
		return "", "", fmt.Errorf("ошибка получения BaseTimeHex: %v", err)
	}

	// Запускает ModuleCrypto с режимом "update_auth" для обновления учётных данных
	conn, err := StartModuleAndConnect("ModuleCrypto.exe", pipeGUID, baseTimeHex, "update_auth")
	if err != nil {
		return "", "", fmt.Errorf("ошибка запуска ModuleCrypto: %v", err)
	}
	defer conn.Close()

	// Формирует JSON с новыми учётными данными для передачи в ModuleCrypto
	credData, err := json.Marshal(map[string]string{
		"Username_MQTT": username,
		"Password_MQTT": password,
	})
	if err != nil {
		return "", "", fmt.Errorf("ошибка сериализации учётных данных: %v", err)
	}

	// Отправляет новые учётные данные в ModuleCrypto через именованный канал
	if err := SendPipeData(conn, credData); err != nil {
		return "", "", fmt.Errorf("ошибка отправки данных в ModuleCrypto: %v", err)
	}

	// Читает ответ от ModuleCrypto
	responseBytes, err := ReadPipeData(conn)
	if err != nil {
		return "", "", fmt.Errorf("ошибка чтения ответа от ModuleCrypto: %v", err)
	}

	// Десериализует ответ ModuleCrypto
	var resp updateMQTTAuthAnswer
	if err := json.Unmarshal(responseBytes, &resp); err != nil {
		return "", "", fmt.Errorf("ошибка разбора ответа ModuleCrypto: %v", err)
	}

	return resp.Answer, resp.Description, nil
}

// sendUpdateMQTTAuthAnswer отправляет ответ серверу о результате обновления MQTT-авторизации
func sendUpdateMQTTAuthAnswer(mqttSvc *MQTTService, answer, description string) {
	resp := updateMQTTAuthAnswer{
		Answer: answer,
	}
	if description != "" {
		resp.Description = description
	}

	data, err := json.Marshal(resp)
	if err != nil {
		log.Printf("Ошибка сериализации ответа UpdateMQTTAuth: %v", err)
		return
	}

	// Публикует ответ в динамический MQTT-топик
	topic := fmt.Sprintf("Client/%s/UpdateMQTTAuth/Answer", mqttSvc.mqttID)

	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()

	if _, err := mqttSvc.client.Publish(ctx, &paho.Publish{
		Topic:   topic,
		Payload: data,
		QoS:     2,
	}); err != nil {
		log.Printf("Ошибка отправки ответа UpdateMQTTAuth: %v", err)
	}
}
