package com.mmo.webapi.shared;

import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneOffset;

import static org.assertj.core.api.Assertions.assertThatThrownBy;

class RequestRateLimiterTest {
    @Test
    void rejectsRequestsPastTheConfiguredLimit() {
        RequestRateLimiter limiter = new RequestRateLimiter(
            Clock.fixed(Instant.parse("2026-09-02T00:00:00Z"), ZoneOffset.UTC));

        limiter.requireAllowance("login:127.0.0.1", 2, Duration.ofMinutes(1));
        limiter.requireAllowance("login:127.0.0.1", 2, Duration.ofMinutes(1));

        assertThatThrownBy(() ->
            limiter.requireAllowance("login:127.0.0.1", 2, Duration.ofMinutes(1)))
            .isInstanceOf(ApiException.class)
            .hasMessageContaining("Too many attempts");
    }
}
