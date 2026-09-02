package com.mmo.webapi.auth;

public record CsrfResponse(String token, String headerName) {
}
