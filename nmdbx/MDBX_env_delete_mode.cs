using System;
using System.Collections.Generic;
using System.Text;

namespace libmdbx;

public enum MDBX_env_delete_mode
{
    /** \brief Just delete the environment's files and directory if any.
     * \note On POSIX systems, processes already working with the database will
     * continue to work without interference until it close the environment.
     * \note On Windows, the behavior of `MDBX_ENV_JUST_DELETE` is different
     * because the system does not support deleting files that are currently
     * memory mapped. */
    MDBX_ENV_JUST_DELETE = 0,
    /** \brief Make sure that the environment is not being used by other
     * processes, or return an error otherwise. */
    MDBX_ENV_ENSURE_UNUSED = 1,
    /** \brief Wait until other processes closes the environment before deletion. */
    MDBX_ENV_WAIT_FOR_UNUSED = 2,
}
