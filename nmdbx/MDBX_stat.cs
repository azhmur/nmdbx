using System.Runtime.InteropServices;

namespace libmdbx;

[StructLayout(LayoutKind.Sequential)]
public struct MDBX_stat
{
    uint ms_psize;          /**< Size of a table page. This is the same for all tables in a database. */
    uint ms_depth;          /**< Depth (height) of the B-tree */
    ulong ms_branch_pages;   /**< Number of internal (non-leaf) pages */
    ulong ms_leaf_pages;     /**< Number of leaf pages */
    ulong ms_overflow_pages; /**< Number of large/overflow pages */
    ulong ms_entries;        /**< Number of data items */
    ulong ms_mod_txnid;      /**< Transaction ID of committed last modification */

    public override string ToString()
    {
        return @$"ms_psize: {ms_psize}
ms_depth: {ms_depth}
ms_branch_pages: {ms_branch_pages}
ms_leaf_pages: {ms_leaf_pages}
ms_overflow_pages: {ms_overflow_pages}
ms_entries: {ms_entries}
ms_mod_txnid: {ms_mod_txnid}";
    }
}
