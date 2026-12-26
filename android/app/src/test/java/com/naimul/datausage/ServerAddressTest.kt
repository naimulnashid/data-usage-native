package com.naimul.datausage

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** A typed address is either usable, or refused with the words that fix it. */
class ServerAddressTest {
    private fun says(address: String, part: String) {
        val problem = ServerAddress.problem(address)
        assertTrue("$address: $problem", problem != null && problem.contains(part))
    }

    @Test
    fun usableAddressesPass() {
        for (a in listOf("http://192.168.1.20:7843", " http://192.168.1.20:7843/ ", "https://pc.local", "HTTP://PC:7843", "http://[fe80::1]:7843")) {
            assertNull(a, ServerAddress.problem(a))
        }
    }

    @Test
    fun aSlipInHttpIsShownPutRight() {
        // The address that started this: "//" left out on a phone keyboard.
        says("http:192.168.1.20:7843", "It should read http://192.168.1.20:7843")
        says("http:/192.168.1.20:7843", "It should read http://192.168.1.20:7843")
        says("http//192.168.1.20:7843", "It should read http://192.168.1.20:7843")
        says("http:///192.168.1.20:7843", "It should read http://192.168.1.20:7843")
    }

    @Test
    fun aMissingOrOtherSchemeIsNamed() {
        says("192.168.1.20:7843", "e.g. http://192.168.1.20:7843")
        says("pc.local:7843", "e.g. http://pc.local:7843")
        says("ftp://192.168.1.20", "\"ftp://\" is not supported")
    }

    @Test
    fun aBadPortIsQuoted() {
        says("http://192.168.1.20:78a3", "\"78a3\" is not a number")
        says("http://192.168.1.20:70000", "70000 is out of range")
        says("http://192.168.1.20:", "Nothing after the \":\"")
    }

    @Test
    fun whatDoesNotBelongIsRefused() {
        says("", "Enter your PC's address")
        says("http://", "No PC address")
        says("http://192.168.1.20:78 43", "contains a space")
        says("http://me:secret@192.168.1.20", "Remove the \"me:secret@\"")
        says("http://192.168.1.20:7843/api/ingest", "Remove \"/api/ingest\"")
    }

    @Test
    fun aFailureWithoutAPortSaysWhichWasTried() {
        assertTrue(ServerAddress.failureHint("http://192.168.1.20")!!.contains("tried 80"))
        assertTrue(ServerAddress.failureHint("https://192.168.1.20")!!.contains("tried 443"))
        assertNull(ServerAddress.failureHint("http://192.168.1.20:7843"))
        assertNotNull(ServerAddress.EXAMPLE)
        assertEquals(null, ServerAddress.problem(ServerAddress.EXAMPLE))
    }
}
