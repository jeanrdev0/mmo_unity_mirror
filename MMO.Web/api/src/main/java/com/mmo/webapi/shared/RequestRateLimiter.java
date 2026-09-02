package com.mmo.webapi.shared;

import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.stereotype.Component;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.util.concurrent.ConcurrentHashMap;

@Component
public class RequestRateLimiter {
    private static final int MAX_TRACKED_CLIENTS = 100_000;

    private final ConcurrentHashMap<String, Window> windows = new ConcurrentHashMap<>();
    private final Clock clock;

    public RequestRateLimiter(Clock clock) {
        this.clock = clock;
    }

    public void requireAllowance(String key, int limit, Duration duration) {
        Instant now = Instant.now(clock);
        if (windows.size() >= MAX_TRACKED_CLIENTS && !windows.containsKey(key)) {
            throw tooManyRequests();
        }

        Window window = windows.computeIfAbsent(key, ignored -> new Window(now.plus(duration)));
        if (!window.tryAcquire(now, limit, duration)) {
            throw tooManyRequests();
        }
    }

    @Scheduled(fixedDelay = 60_000)
    void removeExpiredWindows() {
        Instant now = Instant.now(clock);
        windows.entrySet().removeIf(entry -> entry.getValue().isExpired(now));
    }

    private static ApiException tooManyRequests() {
        return new ApiException(
            org.springframework.http.HttpStatus.TOO_MANY_REQUESTS,
            "Too many attempts. Wait a minute and try again.");
    }

    private static final class Window {
        private Instant expiresAt;
        private int requests;

        private Window(Instant expiresAt) {
            this.expiresAt = expiresAt;
        }

        private synchronized boolean tryAcquire(Instant now, int limit, Duration duration) {
            if (!now.isBefore(expiresAt)) {
                expiresAt = now.plus(duration);
                requests = 0;
            }

            if (requests >= limit) {
                return false;
            }

            requests++;
            return true;
        }

        private synchronized boolean isExpired(Instant now) {
            return !now.isBefore(expiresAt);
        }
    }
}
