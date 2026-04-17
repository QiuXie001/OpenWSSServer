# WSS 服务使用声明

## 1. 服务目标

- 本服务用于小程序与网页的双向实时通信。
- 双端通过相同的 `identity` 建立逻辑会话归属。
- 服务提供 ACK 确认、超时重试投递、重试超限断连、限流与签名鉴权能力。

## 2. 连接地址

- WebSocket 路径：`/ws`（可在 `appsettings.json` 中通过 `Wss:RoutePath` 配置）。
- 示例：`wss://localhost:7205/ws?...query...`

## 3. 连接鉴权参数（Query）

- `clientType`：`miniapp` 或 `web`
- `identity`：业务标识字符串（小程序和网页需一致）
- `ts`：Unix 时间戳（秒）
- `nonce`：随机串，单次使用
- `sign`：签名值（`HMACSHA256` 小写 hex）

签名原文格式：

```text
{clientType}|{identity}|{ts}|{nonce}
```

签名密钥：

- 读取 `Wss:Auth:SharedSecret`

## 4. 协议消息

客户端发消息（业务投递）：

```json
{
  "type": "publish",
  "target": "peer",
  "requireAck": true,
  "payload": {
    "text": "hello"
  }
}
```

客户端发消息（ACK）：

```json
{
  "type": "ack",
  "deliveryId": "server-delivery-id"
}
```

服务端推送（投递）：

```json
{
  "type": "delivery",
  "deliveryId": "server-generated-id",
  "identity": "same-business-id",
  "fromClientType": "miniapp",
  "payload": {
    "text": "hello"
  },
  "sentAt": "2026-04-17T00:00:00+00:00"
}
```

服务端推送（系统提示）：

```json
{
  "type": "system",
  "code": "invalid_payload",
  "message": "Payload is not valid json."
}
```

## 5. target 路由规则

- `peer`：默认值，自动转发到对端类型（miniapp -> web，web -> miniapp）
- `miniapp`：仅转发给同 identity 的小程序连接
- `web`：仅转发给同 identity 的网页连接
- `all`：转发给同 identity 下所有连接（不包含发送方自己）

## 6. ACK 与重试机制

- 当 `requireAck=true` 时，服务端为每个接收端生成一个 `deliveryId` 并追踪 ACK。
- 接收端必须回传 `type=ack` + `deliveryId`。
- 在 `Wss:Ack:RetryIntervalSeconds` 周期内未 ACK，则重试投递。
- 超过 `Wss:Ack:MaxRetries` 后，服务端断开该未 ACK 的接收连接。

## 7. 运行防护与限制

- 最大总连接数：`Wss:MaxConnections`
- 单 IP 最大连接数：`Wss:MaxConnectionsPerIp`
- 单 IP 握手限流（每分钟）：`Wss:HandshakeRateLimitPerMinute`
- 最大消息体（字节）：`Wss:MaxMessageBytes`
- 空闲超时（秒）：`Wss:IdleTimeoutSeconds`

## 8. 上线建议

- 在生产环境强制 `Wss:Auth:RequireSignature=true`。
- 使用高强度密钥替换 `Wss:Auth:SharedSecret`。
- 配置真实证书并仅开放 `wss://` 入口。
- 在网关层配合 WAF / 反向代理进行额外限流与审计。

