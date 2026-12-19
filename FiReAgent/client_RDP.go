package main

import (
	"encoding/json"
	"fmt"
	"log"
	"strings"

	"github.com/google/uuid"
)

// RDPData описывает данные, передаваемые модулю ModuleRDP.exe
type RDPData struct {
	Token        string `json:"Token"`
	MqttID       string `json:"mqttID"`
	URL          string `json:"URL"`
	PortQUIC     string `json:"PortQUIC"`
	ServerCaCert []byte `json:"serverCaCert"`
	ClientCert   []byte `json:"clientCert"`
	ClientKey    []byte `json:"clientKey"`
}

// processRDPMessage запускает ModuleRDP.exe и ждёт завершения RDP-сессии
func processRDPMessage(mqttSvc *MQTTService, message []byte) error {
	var cmd struct {
		Token string `json:"Token"`
	}
	if err := json.Unmarshal(message, &cmd); err != nil {
		return fmt.Errorf("ошибка разбора JSON: %v", err)
	}
	token := strings.TrimSpace(cmd.Token)
	if token == "" || len(token) > 128 {
		return fmt.Errorf("пустой или недопустимый токен RDP")
	}

	// Параметры QUIC и mTLS-сертификаты из криптомодуля
	urlQUIC, portQUIC, serverCaCert, clientCert, clientKey, err := getQUICFromCrypto()
	if err != nil {
		return fmt.Errorf("ошибка получения данных подключения и сертификатов: %v", err)
	}
	defer clearSensitive(serverCaCert, clientCert, clientKey)

	dataBytes, err := json.Marshal(RDPData{
		Token:        token,
		MqttID:       mqttSvc.mqttID,
		URL:          urlQUIC,
		PortQUIC:     portQUIC,
		ServerCaCert: serverCaCert,
		ClientCert:   clientCert,
		ClientKey:    clientKey,
	})
	if err != nil {
		return fmt.Errorf("ошибка сериализации JSON: %v", err)
	}

	pipeGUID := uuid.New().String()
	baseTimeHex, err := GetBaseTimeHex()
	if err != nil {
		return fmt.Errorf("ошибка получения BaseTimeHex: %v", err)
	}

	conn, err := StartModuleAndConnect("ModuleRDP.exe", pipeGUID, baseTimeHex)
	if err != nil {
		return err
	}
	defer conn.Close() // Закрытие канала также останавливает туннель в модуле

	if err := SendPipeData(conn, dataBytes); err != nil {
		return fmt.Errorf("ошибка отправки данных в канал: %v", err)
	}
	clearSensitive(dataBytes)

	// Блокируется на всё время RDP-сессии; модуль отвечает при её завершении
	responseBytes, err := ReadPipeData(conn)
	if err != nil {
		return fmt.Errorf("ошибка чтения результата ModuleRDP: %v", err)
	}

	var moduleResp struct {
		RDP_Execution string `json:"RDP_Execution"`
		Description   string `json:"Description"`
		Answer        string `json:"Answer"`
	}
	if err := json.Unmarshal(responseBytes, &moduleResp); err != nil {
		return fmt.Errorf("ошибка разбора ответа модуля: %v", err)
	}
	log.Printf("ModuleRDP: %s. %s (%s)", moduleResp.RDP_Execution, moduleResp.Description, moduleResp.Answer)
	return nil
}
