import { Injectable } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { API_BASE_URL, AUTH_TOKEN_KEY } from '../constants/app.constants';

export const NOTIFICATIONS_HUB_URL = `${API_BASE_URL.replace(/\/api\/?$/, '')}/hubs/notifications`;
const RESTART_DELAY_MS = 5_000;

/**
 * One shared SignalR connection for P2-04 live notifications. Events carry only the notification id;
 * listeners reload from the REST API. The server closes the connection when the access token
 * expires; we then reconnect with whatever token is current (the HTTP interceptor refreshes it).
 */
@Injectable({ providedIn: 'root' })
export class RealtimeNotificationService {
  /** A new notification was committed for the signed-in user. */
  readonly created$ = new Subject<string>();
  /** The connection came back after a drop: counts may be stale. */
  readonly reconnected$ = new Subject<void>();

  /** Some task changed, by anyone. Says nothing more: ask the API what this user may see now. */
  readonly tasksChanged$ = new Subject<void>();

  private wasConnected = false;
  private connection: HubConnection | null = null;
  private restartTimer?: ReturnType<typeof setTimeout>;
  private users = 0;

  start() {
    this.users++;
    if (this.connection) return;
    const connection = new HubConnectionBuilder()
      // Bearer token only, no cookies: keeps the cross-origin call within the API's CORS policy
      // (credentials are not allowed there, and the hub does not need them).
      .withUrl(NOTIFICATIONS_HUB_URL, { accessTokenFactory: () => localStorage.getItem(AUTH_TOKEN_KEY) ?? '', withCredentials: false })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();
    connection.on('NotificationCreated', (event: { id: string }) => this.created$.next(event.id));
    connection.on('TasksChanged', () => this.tasksChanged$.next());
    connection.onreconnected(() => { this.reconnected$.next(); this.tasksChanged$.next(); });
    connection.onclose(() => this.scheduleRestart());
    this.connection = connection;
    void this.connect();
  }

  stop() {
    this.users = Math.max(0, this.users - 1);
    if (this.users > 0) return;
    clearTimeout(this.restartTimer);
    const connection = this.connection;
    this.connection = null;
    void connection?.stop();
  }

  private async connect() {
    const connection = this.connection;
    if (!connection || connection.state !== HubConnectionState.Disconnected) return;
    if (!localStorage.getItem(AUTH_TOKEN_KEY)) return;
    try {
      await connection.start();
      this.reconnected$.next();
      if (this.wasConnected) this.tasksChanged$.next();
      this.wasConnected = true;
    } catch {
      this.scheduleRestart();
    }
  }

  private scheduleRestart() {
    clearTimeout(this.restartTimer);
    if (!this.connection) return;
    this.restartTimer = setTimeout(() => void this.connect(), RESTART_DELAY_MS);
  }
}
