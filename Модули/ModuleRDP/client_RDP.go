// Copyright (c) 2025-2026 Otto
// Лицензия: MIT (см. LICENSE)

package main

import (
	"context"
	"crypto/tls"
	"crypto/x509"
	"encoding/binary"
	"fmt"
	"io"
	"net"
	"strings"
	"time"

	"github.com/quic-go/quic-go"
)

const (
	localRDPAddr      = "127.0.0.1:3389" // Локальный RDP (RDP Wrapper)
	rdpALPN           = "quic-rdp-tunnel"
	statusOK     byte = 0
)

// RunTunnel устанавливает QUIC-туннель и проксирует байты до закрытия любой из сторон
func RunTunnel(ctx context.Context, d *ModuleData) string {
	serverCAPool := x509.NewCertPool()
	if !serverCAPool.AppendCertsFromPEM(d.ServerCaCert) {
		return createResponse("Ошибка", "не удалось добавить CA сертификат")
	}
	certificate, err := tls.X509KeyPair(d.ClientCert, d.ClientKey)
	if err != nil {
		return createResponse("Ошибка", fmt.Sprintf("не удалось загрузить пару ключей: %v", err))
	}
	defer clearSensitive(&certificate)

	tlsConfig := &tls.Config{
		Certificates:       []tls.Certificate{certificate},
		InsecureSkipVerify: false,
		RootCAs:            serverCAPool,
		NextProtos:         []string{rdpALPN},
	}

	host, port := strings.TrimSpace(d.URL), strings.TrimSpace(d.PortQUIC)
	if host == "" || port == "" {
		return createResponse("Ошибка", "пустой URL или порт QUIC-сервера")
	}
	addr := net.JoinHostPort(host, port)

	// Локальный RDP только проверяется и сразу закрывается (настоящее соединение откроется по сигналу сервера)
	localOK := byte(1)
	if probe, perr := net.DialTimeout("tcp", localRDPAddr, 5*time.Second); perr != nil {
		localOK = 0
		WriteToLogFile("Локальный RDP %s недоступен: %v", localRDPAddr, perr)
	} else {
		_ = probe.Close()
	}

	dialCtx, dialCancel := context.WithTimeout(ctx, 20*time.Second)
	conn, err := quic.DialAddr(dialCtx, addr, tlsConfig, &quic.Config{
		KeepAlivePeriod: 15 * time.Second,
		MaxIdleTimeout:  120 * time.Second,
	})
	dialCancel()
	if err != nil {
		WriteToLogFile("Ошибка подключения к QUIC серверу: %v", err)
		return createResponse("Ошибка", fmt.Sprintf("ошибка подключения к QUIC серверу: %v", err))
	}
	defer conn.CloseWithError(0, "")

	// Остановка по сигналу ctx (канал с FiReAgent закрыт)
	stopConn := context.AfterFunc(ctx, func() { conn.CloseWithError(0, "") })
	defer stopConn()

	stream, err := conn.OpenStreamSync(ctx)
	if err != nil {
		WriteToLogFile("Ошибка открытия потока: %v", err)
		return createResponse("Ошибка", fmt.Sprintf("ошибка открытия потока: %v", err))
	}

	// Заголовок: [len][token][len][mqttID][localOK]
	if err := sendData(stream, []byte(d.Token)); err != nil {
		return createResponse("Ошибка", fmt.Sprintf("ошибка отправки токена: %v", err))
	}
	if err := sendData(stream, []byte(d.MqttID)); err != nil {
		return createResponse("Ошибка", fmt.Sprintf("ошибка отправки mqttID: %v", err))
	}
	if _, err := stream.Write([]byte{localOK}); err != nil {
		return createResponse("Ошибка", fmt.Sprintf("ошибка отправки флага локального RDP: %v", err))
	}

	_ = stream.SetReadDeadline(time.Now().Add(15 * time.Second))
	if err := readStatus(stream); err != nil {
		WriteToLogFile("Сервер отклонил туннель: %v", err)
		return createResponse("Ошибка", err.Error())
	}
	_ = stream.SetReadDeadline(time.Time{})

	WriteToLogFile("QUIC-поток установлен, ожидание подключения администратора")

	// Ждёт сигнал сервера "админ подключился" (до 90 секунд; при закрытии сессии придёт ошибка чтения)
	var start [1]byte
	if _, err := io.ReadFull(stream, start[:]); err != nil {
		WriteToLogFile("Сессия закрыта до подключения администратора: %v", err)
		return createResponse("Ошибка", "администратор не подключился или сессия закрыта")
	}

	// Только теперь открывает настоящее соединение с локальным RDP
	local, err := net.DialTimeout("tcp", localRDPAddr, 5*time.Second)
	if err != nil {
		WriteToLogFile("Локальный RDP %s недоступен: %v", localRDPAddr, err)
		return createResponse("Ошибка", fmt.Sprintf("локальный RDP недоступен: %v", err))
	}
	defer local.Close()
	stopLocal := context.AfterFunc(ctx, func() { _ = local.Close() })
	defer stopLocal()

	WriteToLogFile("RDP-туннель установлен")
	pipeBidirectional(local, stream)

	WriteToLogFile("RDP-туннель закрыт")
	return createResponse("Успех", "RDP-сессия завершена")
}

// pipeBidirectional связывает локальный TCP и QUIC-поток; закрывает оба при завершении
func pipeBidirectional(a net.Conn, s *quic.Stream) {
	done := make(chan struct{}, 2)
	go func() { _, _ = io.Copy(s, a); _ = s.Close(); done <- struct{}{} }()
	go func() {
		_, _ = io.Copy(a, s)
		if tc, ok := a.(*net.TCPConn); ok {
			_ = tc.CloseWrite()
		}
		done <- struct{}{}
	}()
	<-done
	select {
	case <-done:
	case <-time.After(3 * time.Second):
	}
	_ = a.Close()
	s.CancelRead(0)
	s.CancelWrite(0)
}

// sendData отправляет данные через QUIC stream с указанием длины
func sendData(stream *quic.Stream, data []byte) error {
	if err := binary.Write(stream, binary.BigEndian, uint16(len(data))); err != nil {
		return err
	}
	_, err := stream.Write(data)
	return err
}

// readStatus читает статус сервера (0 = OK, иначе код и текст ошибки)
func readStatus(r io.Reader) error {
	var st byte
	if err := binary.Read(r, binary.BigEndian, &st); err != nil {
		return fmt.Errorf("ошибка чтения статуса сервера: %v", err)
	}
	if st == statusOK {
		return nil
	}
	var code, msgLen uint16
	if err := binary.Read(r, binary.BigEndian, &code); err != nil {
		return err
	}
	if err := binary.Read(r, binary.BigEndian, &msgLen); err != nil {
		return err
	}
	msg := make([]byte, msgLen)
	if _, err := io.ReadFull(r, msg); err != nil {
		return err
	}
	return fmt.Errorf("ошибка со стороны сервера (%d): %s", code, string(msg))
}
