-- Synthetic interoperability fixture. Administrator password is "Example 小密 2026".
-- PBKDF2-HMAC-SHA256 / 600000 rounds. TOTP uses the public RFC 6238 SHA-1 example.
INSERT INTO settings (id, salt, admin_hash, shortcuts, api_key) VALUES (
    1, '8B31EBBA-8516-40C7-8D47-06453A1F48CD', 'jkxkm9amDBGBZIWlqvxuEwVA/v7eIeev+EpLasEBAT0=',
    '["toggle",{"keyCode":0,"flags":2304},"both",{"keyCode":11,"flags":4608}]', ''
);
INSERT INTO accounts(id, title, login, password, category, otp) VALUES (
    '143EFA90-87B1-4658-8AD0-5AC8B1238C88', '跨平台测试', 'example@example.invalid', ' test+{Tab}🙂 ', '示例',
    '{"seed":"MTIzNDU2Nzg5MDEyMzQ1Njc4OTA=","algorithm":"SHA1","digits":8,"period":30,"issuer":"Fixture","label":"Sample"}'
);
