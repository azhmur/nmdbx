namespace nmdbx.Orm;

/// <summary>Opens the maps of entities and indexes.</summary>
internal static class EntityMaps
{
    /// <summary>
    /// Opens the map, which a read-write transaction creates if it doesn't exist. A read-only transaction can't, so it
    /// returns false for a missing map.
    /// </summary>
    /// <exception cref="IncompatibleOperationException">The map exists with other modes.</exception>
    public static bool Open(Txn txn, string name, KeyMode keyMode, ValueMode valueMode, Type entityType,
        out MapHandle map, out bool created)
    {
        // A read-only transaction looks for the map first, rather than opening one its snapshot doesn't have, which
        // libmdbx can return as valid, or close for the other transactions using it: see Txn.OpenMap.
        if (txn.IsReadOnly && !txn.HasMap(name))
        {
            (map, created) = (default, false);
            return false;
        }

        var flags = (MDBX_db_flags)keyMode | (MDBX_db_flags)valueMode;
        var error = Native.mdbx_dbi_open(txn.Handle, name, flags, out var dbi);
        created = error == MDBX_error.MDBX_NOTFOUND && !txn.IsReadOnly;
        if (error == MDBX_error.MDBX_NOTFOUND && txn.IsReadOnly)
        {
            map = default;
            return false;
        }

        // Throws the appropriate exception for any other error.
        map = error == MDBX_error.MDBX_SUCCESS ? new MapHandle(dbi)
            : created ? txn.CreateMap(name, keyMode, valueMode)
            : txn.OpenMap(name, flags);

        // Opening a map in a new transaction can succeed with the flags it was created with, rather than the requested
        // ones, so an existing map of another kind would get keys it can't order.
        var actual = txn.GetMapFlags(map);
        if (actual.KeyMode != keyMode || actual.ValueMode != valueMode)
        {
            throw new IncompatibleOperationException(MDBX_error.MDBX_INCOMPATIBLE,
                $"The map \"{name}\" has {actual.KeyMode} keys and {actual.ValueMode} values, while "
                + $"{entityType.Name} needs {keyMode} keys and {valueMode} values.");
        }

        return true;
    }
}
