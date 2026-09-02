package com.mmo.webapi.account;

import java.time.Instant;

public record AccountResponse(long id, String username, Instant createdAt) {
    public static AccountResponse from(Account account) {
        return new AccountResponse(account.getId(), account.getUsername(), account.getCreatedAt());
    }
}
