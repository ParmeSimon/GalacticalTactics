// Petit coffre du trousseau iOS (Keychain) : les secrets du jeu (session du serveur en ligne) n'y sont lisibles que par
// l'application, chiffrés par iOS, et jamais copiés dans les sauvegardes iCloud ou sur un autre appareil
// (kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly).

#import <Foundation/Foundation.h>
#import <Security/Security.h>

static NSString* const GTService = @"com.galacticaltactics.game.secrets";

static NSMutableDictionary* GTQuery(const char* key)
{
    return [@{
        (__bridge id)kSecClass: (__bridge id)kSecClassGenericPassword,
        (__bridge id)kSecAttrService: GTService,
        (__bridge id)kSecAttrAccount: [NSString stringWithUTF8String:key],
    } mutableCopy];
}

extern "C"
{
    // Vrai (1) si la valeur est enregistrée.
    int GT_KeychainSet(const char* key, const char* value)
    {
        if (key == NULL || value == NULL) return 0;
        NSMutableDictionary* query = GTQuery(key);
        SecItemDelete((__bridge CFDictionaryRef)query);
        query[(__bridge id)kSecValueData] = [[NSString stringWithUTF8String:value] dataUsingEncoding:NSUTF8StringEncoding];
        query[(__bridge id)kSecAttrAccessible] = (__bridge id)kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly;
        return SecItemAdd((__bridge CFDictionaryRef)query, NULL) == errSecSuccess ? 1 : 0;
    }

    // La valeur (à libérer par le C# : Unity libère les chaînes rendues par strdup), ou NULL.
    char* GT_KeychainGet(const char* key)
    {
        if (key == NULL) return NULL;
        NSMutableDictionary* query = GTQuery(key);
        query[(__bridge id)kSecReturnData] = @YES;
        query[(__bridge id)kSecMatchLimit] = (__bridge id)kSecMatchLimitOne;
        CFTypeRef result = NULL;
        if (SecItemCopyMatching((__bridge CFDictionaryRef)query, &result) != errSecSuccess || result == NULL) return NULL;
        NSData* data = (__bridge_transfer NSData*)result;
        NSString* text = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding];
        return text == nil ? NULL : strdup([text UTF8String]);
    }

    void GT_KeychainDelete(const char* key)
    {
        if (key == NULL) return;
        SecItemDelete((__bridge CFDictionaryRef)GTQuery(key));
    }
}
