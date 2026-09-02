package com.mmo.webapi.account;

import java.io.Serializable;
import java.security.Principal;

public record AccountPrincipal(long accountId, String username) implements Principal, Serializable {
    @Override
    public String getName() {
        return username;
    }
}
